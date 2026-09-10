using System.Text.Json;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Payments;

/// <summary>
/// 疑似決済会社「SandboxPay」の処理本体。
/// <para>
/// 本番環境では決済代行会社のサーバー上で動く処理にあたる。ローカルだけで決済連携を
/// 一通り動かせるように、同じ仕組みをこのクラスで再現している。加盟店側（本システム）の
/// データには触れず、<see cref="SandboxGatewayRecord"/> だけを台帳として使う。
/// </para>
/// <para>
/// カード番号は台帳にも保存せず、判定に使ったあとはブランドと下 4 桁だけを残す。
/// </para>
/// </summary>
public class SandboxPaymentProcessor(IDbContextFactory<EcShopDbContext> dbFactory)
{
    /// <summary>決済代行会社のコード。</summary>
    public const string Provider = "sandboxpay";

    /// <summary>テストカードの挙動。</summary>
    private static readonly Dictionary<string, (string Code, string Message)> DeclineCards = new()
    {
        ["4000000000000002"] = ("card_declined", "カード会社によりお取引が承認されませんでした。"),
        ["4000000000009995"] = ("insufficient_funds", "残高不足のためお取引が承認されませんでした。"),
        ["4000000000000069"] = ("expired_card", "カードの有効期限が切れています。"),
        ["4000000000000119"] = ("processing_error", "決済処理中にエラーが発生しました。時間をおいてお試しください。"),
    };

    /// <summary>3-D セキュア認証を要求するテストカード。</summary>
    private const string ThreeDSecureCard = "4000000000003220";

    /// <summary>与信の有効期間。</summary>
    private static readonly TimeSpan AuthorizationLifetime = TimeSpan.FromDays(60);

    /// <summary>与信を取得する。</summary>
    public async Task<GatewayResult> AuthorizeAsync(GatewayAuthorizeRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var cached = await FindByIdempotencyKeyAsync(db, request.IdempotencyKey, ct);
        if (cached is not null) return cached;

        var digits = request.Card.DigitsOnly;
        var brand = CardValidator.DetectBrand(digits);
        var last4 = digits.Length >= 4 ? digits[^4..] : null;

        // 送信内容の記録にはカード番号を含めない。
        var requestJson = Json(new
        {
            order_no = request.OrderNo,
            amount = request.Amount,
            currency = request.Currency,
            card = new { brand, last4, exp = $"{request.Card.ExpiryMonth:D2}/{request.Card.ExpiryYear}" },
            capture = request.CaptureImmediately,
            idempotency_key = request.IdempotencyKey,
        });

        if (request.Amount <= 0)
            return GatewayResult.Fail("invalid_amount", "請求金額が不正です。", requestJson);

        if (!CardValidator.IsLuhnValid(digits))
            return GatewayResult.Fail("invalid_number", "カード番号が正しくありません。", requestJson,
                Json(new { error = "invalid_number" }));

        if (brand == "UNKNOWN")
            return GatewayResult.Fail("unsupported_brand", "このカードブランドはご利用いただけません。", requestJson,
                Json(new { error = "unsupported_brand" }));

        if (!CardValidator.IsExpiryValid(request.Card.ExpiryMonth, request.Card.ExpiryYear, DateTime.Now))
            return GatewayResult.Fail("expired_card", "カードの有効期限が切れています。", requestJson,
                Json(new { error = "expired_card" }));

        if (!CardValidator.IsSecurityCodeValid(brand, request.Card.SecurityCode))
            return GatewayResult.Fail("invalid_cvc", "セキュリティコードが正しくありません。", requestJson,
                Json(new { error = "invalid_cvc" }));

        if (DeclineCards.TryGetValue(digits, out var decline))
        {
            var failed = GatewayResult.Fail(decline.Code, decline.Message, requestJson,
                Json(new { error = decline.Code }));
            await RecordAsync(db, request, brand, last4, PaymentStatus.Failed, failed, ct);
            return failed;
        }

        var paymentId = NewId("pay");

        // 3-D セキュアが必要なカードは、認証用のトークンを返して購入者を遷移させる。
        if (digits == ThreeDSecureCard)
        {
            var token = NewId("tds").Replace("tds_", "");
            var pendingResult = new GatewayResult
            {
                Succeeded = true,
                Status = PaymentStatus.RequiresAction,
                ProviderPaymentId = paymentId,
                ProviderTransactionId = NewId("txn"),
                Code = "requires_action",
                Message = "本人認証（3-D セキュア）が必要です。",
                ActionUrl = $"/payments/3ds/{token}",
                CardBrand = brand,
                CardLast4 = last4,
                Amount = request.Amount,
                RequestJson = requestJson,
                ResponseJson = Json(new { id = paymentId, status = "requires_action", three_d_secure_token = token }),
            };

            await RecordAsync(db, request, brand, last4, PaymentStatus.RequiresAction, pendingResult, ct,
                paymentId: paymentId, threeDSecureToken: token);
            return pendingResult;
        }

        var status = request.CaptureImmediately ? PaymentStatus.Captured : PaymentStatus.Authorized;
        var result = new GatewayResult
        {
            Succeeded = true,
            Status = status,
            ProviderPaymentId = paymentId,
            ProviderTransactionId = NewId("txn"),
            Code = "approved",
            Message = request.CaptureImmediately ? "決済が完了しました。" : "与信を取得しました。",
            CardBrand = brand,
            CardLast4 = last4,
            ExpiresAt = DateTime.Now.Add(AuthorizationLifetime),
            Amount = request.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new
            {
                id = paymentId,
                status = request.CaptureImmediately ? "captured" : "authorized",
                amount = request.Amount,
                card = new { brand, last4 },
            }),
        };

        await RecordAsync(db, request, brand, last4, status, result, ct, paymentId: paymentId);
        return result;
    }

    /// <summary>3-D セキュア認証の結果を反映する。</summary>
    public async Task<GatewayResult> ConfirmThreeDSecureAsync(GatewayThreeDSecureRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var record = await db.SandboxGatewayRecords
            .FirstOrDefaultAsync(r => r.ThreeDSecureToken == request.Token, ct);
        if (record is null)
            return GatewayResult.Fail("token_not_found", "認証情報が見つかりません。もう一度お手続きください。");

        if (record.Status != PaymentStatus.RequiresAction)
            return GatewayResult.Fail("already_processed", "この認証は既に完了しています。");

        var requestJson = Json(new { token = request.Token, approved = request.Approved });

        if (!request.Approved)
        {
            record.Status = PaymentStatus.Failed;
            record.ThreeDSecureToken = null;
            record.UpdatedAt = DateTime.Now;
            await db.SaveChangesAsync(ct);

            return GatewayResult.Fail("authentication_failed", "本人認証に失敗したため、お支払いを完了できませんでした。",
                requestJson, Json(new { id = record.PaymentId, status = "failed" }));
        }

        record.Status = PaymentStatus.Authorized;
        record.ThreeDSecureToken = null;
        record.ExpiresAt = DateTime.Now.Add(AuthorizationLifetime);
        record.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);

        return new GatewayResult
        {
            Succeeded = true,
            Status = PaymentStatus.Authorized,
            ProviderPaymentId = record.PaymentId,
            ProviderTransactionId = NewId("txn"),
            Code = "approved",
            Message = "本人認証が完了し、与信を取得しました。",
            CardBrand = record.CardBrand,
            CardLast4 = record.CardLast4,
            ExpiresAt = record.ExpiresAt,
            Amount = record.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new { id = record.PaymentId, status = "authorized", amount = record.Amount }),
        };
    }

    /// <summary>売上を確定する。</summary>
    public async Task<GatewayResult> CaptureAsync(GatewayCaptureRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var cached = await FindByIdempotencyKeyAsync(db, request.IdempotencyKey, ct);
        if (cached is not null) return cached;

        var requestJson = Json(new { payment_id = request.ProviderPaymentId, amount = request.Amount });

        var record = await db.SandboxGatewayRecords
            .FirstOrDefaultAsync(r => r.PaymentId == request.ProviderPaymentId, ct);
        if (record is null)
            return GatewayResult.Fail("payment_not_found", "決済情報が見つかりません。", requestJson);

        if (record.Status != PaymentStatus.Authorized)
            return GatewayResult.Fail("invalid_state", $"与信済みの決済ではないため確定できません（現在: {record.Status}）。", requestJson);

        if (request.Amount <= 0 || request.Amount > record.Amount)
            return GatewayResult.Fail("invalid_amount", "確定金額が与信金額を超えています。", requestJson);

        record.Status = PaymentStatus.Captured;
        record.CapturedAmount = request.Amount;
        record.IdempotencyKey = request.IdempotencyKey;
        record.UpdatedAt = DateTime.Now;

        var result = new GatewayResult
        {
            Succeeded = true,
            Status = PaymentStatus.Captured,
            ProviderPaymentId = record.PaymentId,
            ProviderTransactionId = NewId("txn"),
            Code = "captured",
            Message = "売上を確定しました。",
            Amount = request.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new { id = record.PaymentId, status = "captured", captured_amount = request.Amount }),
        };

        record.LastResponseJson = Json(result);
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>与信を取り消す。</summary>
    public async Task<GatewayResult> VoidAsync(GatewayVoidRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var cached = await FindByIdempotencyKeyAsync(db, request.IdempotencyKey, ct);
        if (cached is not null) return cached;

        var requestJson = Json(new { payment_id = request.ProviderPaymentId });

        var record = await db.SandboxGatewayRecords
            .FirstOrDefaultAsync(r => r.PaymentId == request.ProviderPaymentId, ct);
        if (record is null)
            return GatewayResult.Fail("payment_not_found", "決済情報が見つかりません。", requestJson);

        if (record.Status is not (PaymentStatus.Authorized or PaymentStatus.RequiresAction or PaymentStatus.AwaitingPayment))
            return GatewayResult.Fail("invalid_state", $"取り消せる状態ではありません（現在: {record.Status}）。", requestJson);

        record.Status = PaymentStatus.Voided;
        record.ThreeDSecureToken = null;
        record.IdempotencyKey = request.IdempotencyKey;
        record.UpdatedAt = DateTime.Now;

        var result = new GatewayResult
        {
            Succeeded = true,
            Status = PaymentStatus.Voided,
            ProviderPaymentId = record.PaymentId,
            ProviderTransactionId = NewId("txn"),
            Code = "voided",
            Message = "与信を取り消しました。",
            Amount = record.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new { id = record.PaymentId, status = "voided" }),
        };

        record.LastResponseJson = Json(result);
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>返金する。全額でも一部でも受け付ける。</summary>
    public async Task<GatewayResult> RefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var cached = await FindByIdempotencyKeyAsync(db, request.IdempotencyKey, ct);
        if (cached is not null) return cached;

        var requestJson = Json(new { payment_id = request.ProviderPaymentId, amount = request.Amount, reason = request.Reason });

        var record = await db.SandboxGatewayRecords
            .FirstOrDefaultAsync(r => r.PaymentId == request.ProviderPaymentId, ct);
        if (record is null)
            return GatewayResult.Fail("payment_not_found", "決済情報が見つかりません。", requestJson);

        if (record.Status is not (PaymentStatus.Captured or PaymentStatus.PartiallyRefunded))
            return GatewayResult.Fail("invalid_state", $"売上確定済みの決済ではないため返金できません（現在: {record.Status}）。", requestJson);

        var refundable = record.CapturedAmount - record.RefundedAmount;
        if (request.Amount <= 0 || request.Amount > refundable)
            return GatewayResult.Fail("invalid_amount", $"返金可能額を超えています（返金可能額 {refundable:N0} 円）。", requestJson);

        record.RefundedAmount += request.Amount;
        record.Status = record.RefundedAmount >= record.CapturedAmount
            ? PaymentStatus.Refunded
            : PaymentStatus.PartiallyRefunded;
        record.IdempotencyKey = request.IdempotencyKey;
        record.UpdatedAt = DateTime.Now;

        var result = new GatewayResult
        {
            Succeeded = true,
            Status = record.Status,
            ProviderPaymentId = record.PaymentId,
            ProviderTransactionId = NewId("rfd"),
            Code = "refunded",
            Message = $"{request.Amount:N0} 円を返金しました。",
            Amount = request.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new
            {
                id = record.PaymentId,
                status = record.Status == PaymentStatus.Refunded ? "refunded" : "partially_refunded",
                refunded_amount = record.RefundedAmount,
            }),
        };

        record.LastResponseJson = Json(result);
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>コンビニ払いの払込票を発行する。</summary>
    public async Task<GatewayResult> IssueSlipAsync(GatewayIssueSlipRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var cached = await FindByIdempotencyKeyAsync(db, request.IdempotencyKey, ct);
        if (cached is not null) return cached;

        var requestJson = Json(new
        {
            order_no = request.OrderNo,
            amount = request.Amount,
            customer_name = request.CustomerName,
            expires_at = request.ExpiresAt,
        });

        if (request.Amount <= 0)
            return GatewayResult.Fail("invalid_amount", "請求金額が不正です。", requestJson);

        var paymentId = NewId("pay");
        var slipNo = Random.Shared.NextInt64(1_000_000_000_00, 9_999_999_999_99).ToString();
        var stores = new[] { "サンドボックスマート", "サンドボックスストア", "サンドボックス百貨" };
        var store = stores[Random.Shared.Next(stores.Length)];

        var result = new GatewayResult
        {
            Succeeded = true,
            Status = PaymentStatus.AwaitingPayment,
            ProviderPaymentId = paymentId,
            ProviderTransactionId = NewId("txn"),
            Code = "slip_issued",
            Message = "払込票を発行しました。",
            SlipNo = slipNo,
            SlipStore = store,
            ExpiresAt = request.ExpiresAt,
            Amount = request.Amount,
            RequestJson = requestJson,
            ResponseJson = Json(new
            {
                id = paymentId,
                status = "awaiting_payment",
                slip_no = slipNo,
                store,
                expires_at = request.ExpiresAt,
            }),
        };

        db.SandboxGatewayRecords.Add(new SandboxGatewayRecord
        {
            PaymentId = paymentId,
            IdempotencyKey = request.IdempotencyKey,
            MerchantOrderNo = request.OrderNo,
            Status = PaymentStatus.AwaitingPayment,
            Amount = request.Amount,
            SlipNo = slipNo,
            ExpiresAt = request.ExpiresAt,
            LastResponseJson = Json(result),
        });
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>
    /// コンビニ払いの入金を疑似的に発生させ、通知（Webhook）用の本文を作る。
    /// 本番環境では、購入者がコンビニで支払った時点で決済代行会社が同じ通知を送ってくる。
    /// </summary>
    public async Task<(bool Ok, string Message, string? Payload)> SimulateSlipPaidAsync(string providerPaymentId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var record = await db.SandboxGatewayRecords
            .FirstOrDefaultAsync(r => r.PaymentId == providerPaymentId, ct);
        if (record is null) return (false, "決済情報が見つかりません。", null);
        if (record.Status != PaymentStatus.AwaitingPayment)
            return (false, $"入金待ちの決済ではありません（現在: {record.Status}）。", null);

        record.Status = PaymentStatus.Captured;
        record.CapturedAmount = record.Amount;
        record.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);

        var payload = Json(new
        {
            id = NewId("evt"),
            type = "payment.captured",
            created_at = DateTime.Now,
            data = new
            {
                payment_id = record.PaymentId,
                order_no = record.MerchantOrderNo,
                status = "captured",
                amount = record.Amount,
                slip_no = record.SlipNo,
            },
        });
        return (true, "入金通知を作成しました。", payload);
    }

    /// <summary>台帳の 1 件を取得する（管理画面の確認用）。</summary>
    public async Task<SandboxGatewayRecord?> FindAsync(string providerPaymentId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.SandboxGatewayRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.PaymentId == providerPaymentId, ct);
    }

    // ---------------- 内部処理 ----------------

    private static async Task<GatewayResult?> FindByIdempotencyKeyAsync(EcShopDbContext db, string key, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(key)) return null;

        var record = await db.SandboxGatewayRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.IdempotencyKey == key, ct);
        if (record?.LastResponseJson is null) return null;

        try
        {
            var cached = JsonSerializer.Deserialize<GatewayResult>(record.LastResponseJson);
            return cached is null ? null : Replay(cached);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>冪等キーによる再送だとわかるようにメッセージへ印を付ける。</summary>
    private static GatewayResult Replay(GatewayResult original) => new()
    {
        Succeeded = original.Succeeded,
        Status = original.Status,
        ProviderPaymentId = original.ProviderPaymentId,
        ProviderTransactionId = original.ProviderTransactionId,
        Code = original.Code,
        Message = original.Message,
        ActionUrl = original.ActionUrl,
        CardBrand = original.CardBrand,
        CardLast4 = original.CardLast4,
        SlipNo = original.SlipNo,
        SlipStore = original.SlipStore,
        ExpiresAt = original.ExpiresAt,
        Amount = original.Amount,
        RequestJson = original.RequestJson,
        ResponseJson = original.ResponseJson,
    };

    private async Task RecordAsync(
        EcShopDbContext db, GatewayAuthorizeRequest request, string? brand, string? last4,
        PaymentStatus status, GatewayResult result, CancellationToken ct,
        string? paymentId = null, string? threeDSecureToken = null)
    {
        db.SandboxGatewayRecords.Add(new SandboxGatewayRecord
        {
            PaymentId = paymentId ?? NewId("pay"),
            IdempotencyKey = request.IdempotencyKey,
            MerchantOrderNo = request.OrderNo,
            Status = status,
            Amount = request.Amount,
            CapturedAmount = status == PaymentStatus.Captured ? request.Amount : 0m,
            CardBrand = brand,
            CardLast4 = last4,
            ThreeDSecureToken = threeDSecureToken,
            ExpiresAt = result.ExpiresAt,
            LastResponseJson = Json(result),
        });
        await db.SaveChangesAsync(ct);
    }

    private static string NewId(string prefix) => $"{prefix}_{Guid.NewGuid():N}"[..24];

    private static string Json(object value) =>
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = false });
}
