using System.Text.Json;
using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EcShop.Core.Services;

/// <summary>決済処理の結果を画面へ返すための情報。</summary>
public sealed class PaymentOutcome
{
    /// <summary>処理後の決済状態。</summary>
    public PaymentStatus Status { get; init; }
    /// <summary>購入者を遷移させる先（3-D セキュアなど）。</summary>
    public string? ActionUrl { get; init; }
    /// <summary>画面に出すメッセージ。</summary>
    public string? Message { get; init; }
    /// <summary>購入者の追加操作が必要か。</summary>
    public bool RequiresAction => Status == PaymentStatus.RequiresAction && !string.IsNullOrEmpty(ActionUrl);
    /// <summary>決済が失敗したか。</summary>
    public bool Failed => Status == PaymentStatus.Failed;
}

/// <summary>
/// 決済代行会社との連携をまとめて受け持つ。
/// 注文の確定・出荷・キャンセルといった業務の節目で呼ばれ、
/// 与信・売上確定・取消・返金・入金通知の反映を行う。
/// </summary>
public class PaymentService(
    EcShopDbContext db,
    PaymentGatewayRegistry gateways,
    PaymentOptions options,
    SettingsService settings,
    ILogger<PaymentService> logger)
{
    /// <summary>売上確定のタイミングを決める設定キー。</summary>
    public const string KeyCaptureMode = "PaymentCaptureMode";

    /// <summary>
    /// 注文に対応する決済レコードを作る。注文と同じトランザクションの中で追加する想定で、
    /// この時点では決済代行会社への通信は行わない。
    /// </summary>
    public Payment CreateForOrder(Order order, PaymentMethod method)
    {
        var status = method.Type switch
        {
            PaymentType.CardOnline => PaymentStatus.Pending,
            PaymentType.ConvenienceStore => PaymentStatus.Pending,
            PaymentType.BankTransfer => PaymentStatus.AwaitingPayment,
            PaymentType.CashOnDelivery => PaymentStatus.NotRequired,
            _ => PaymentStatus.Pending,
        };

        return new Payment
        {
            Type = method.Type,
            ProviderCode = method.IsOnline
                ? (string.IsNullOrWhiteSpace(method.ProviderCode) ? gateways.Default.ProviderCode : method.ProviderCode)
                : null,
            Status = status,
            Amount = order.GrandTotal,
            Currency = "JPY",
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
        };
    }

    /// <summary>
    /// 注文確定後に決済代行会社へ与信または払込票発行を要求する。
    /// 注文のトランザクションを抜けたあとに呼ぶこと（外部通信をトランザクションに含めないため）。
    /// </summary>
    public async Task<ServiceResult<PaymentOutcome>> ProcessAsync(
        int orderId, CardInput? card, string? returnUrl, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult<PaymentOutcome>.Fail("決済情報が見つかりません。");

        // オンライン決済が不要な支払方法は、この時点で行うことがない。
        if (payment.Status is not PaymentStatus.Pending)
            return ServiceResult<PaymentOutcome>.Ok(new PaymentOutcome { Status = payment.Status });

        var order = payment.Order!;
        var gateway = gateways.Resolve(payment.ProviderCode);
        var attempt = await db.PaymentTransactions
            .CountAsync(t => t.PaymentId == payment.Id && (t.Type == PaymentTransactionType.Authorize || t.Type == PaymentTransactionType.Issue), ct) + 1;

        GatewayResult result;
        PaymentTransactionType txType;

        if (payment.Type == PaymentType.CardOnline)
        {
            if (card is null) return ServiceResult<PaymentOutcome>.Fail("カード情報が入力されていません。");

            var captureMode = await GetCaptureModeAsync(ct);
            txType = PaymentTransactionType.Authorize;
            result = await gateway.AuthorizeAsync(new GatewayAuthorizeRequest
            {
                OrderNo = order.OrderNo,
                Amount = payment.Amount,
                Card = card,
                IdempotencyKey = $"auth-{order.OrderNo}-{attempt}",
                CaptureImmediately = captureMode == PaymentCaptureMode.Immediate,
                ReturnUrl = returnUrl,
                CustomerEmail = order.Customer?.Email,
            }, ct);
        }
        else if (payment.Type == PaymentType.ConvenienceStore)
        {
            txType = PaymentTransactionType.Issue;
            result = await gateway.IssueSlipAsync(new GatewayIssueSlipRequest
            {
                OrderNo = order.OrderNo,
                Amount = payment.Amount,
                CustomerName = order.ShipToName,
                ExpiresAt = DateTime.Today.AddDays(options.SlipExpiryDays).AddHours(23),
                IdempotencyKey = $"slip-{order.OrderNo}-{attempt}",
            }, ct);
        }
        else
        {
            return ServiceResult<PaymentOutcome>.Ok(new PaymentOutcome { Status = payment.Status });
        }

        ApplyResult(payment, result);
        AddTransaction(payment, txType, result, actor);

        if (result.Succeeded && result.Status == PaymentStatus.Captured)
            await MarkOrderPaidAsync(order, actor, "決済が完了しました。", ct);

        await db.SaveChangesAsync(ct);

        if (!result.Succeeded)
        {
            logger.LogWarning("決済に失敗しました。order={OrderNo} code={Code}", order.OrderNo, result.Code);
            return ServiceResult<PaymentOutcome>.Fail(result.Message ?? "決済に失敗しました。");
        }

        return ServiceResult<PaymentOutcome>.Ok(new PaymentOutcome
        {
            Status = payment.Status,
            ActionUrl = payment.ActionUrl,
            Message = result.Message,
        });
    }

    /// <summary>3-D セキュア認証の結果を決済代行会社へ伝え、決済を確定または失敗させる。</summary>
    public async Task<ServiceResult<PaymentOutcome>> ConfirmThreeDSecureAsync(
        string token, bool approved, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.ActionToken == token, ct);
        if (payment is null) return ServiceResult<PaymentOutcome>.Fail("認証情報が見つかりません。もう一度お手続きください。");
        if (payment.Status != PaymentStatus.RequiresAction)
            return ServiceResult<PaymentOutcome>.Fail("この決済の認証は既に完了しています。");

        var gateway = gateways.Resolve(payment.ProviderCode);
        var result = await gateway.ConfirmThreeDSecureAsync(new GatewayThreeDSecureRequest
        {
            Token = token,
            Approved = approved,
        }, ct);

        ApplyResult(payment, result);
        payment.ActionToken = null;
        payment.ActionUrl = null;
        AddTransaction(payment, PaymentTransactionType.ThreeDSecure, result, actor);
        await db.SaveChangesAsync(ct);

        if (!result.Succeeded)
            return ServiceResult<PaymentOutcome>.Fail(result.Message ?? "本人認証に失敗しました。");

        // 即時売上の設定なら、認証が通った時点で売上まで確定させる。
        if (await GetCaptureModeAsync(ct) == PaymentCaptureMode.Immediate && payment.CanCapture)
        {
            var captured = await CaptureAsync(payment.OrderId, actor, ct);
            if (!captured.Succeeded) return ServiceResult<PaymentOutcome>.Fail(captured.Error!);
        }

        return ServiceResult<PaymentOutcome>.Ok(new PaymentOutcome
        {
            Status = payment.Status,
            Message = result.Message,
        });
    }

    /// <summary>売上を確定する。</summary>
    public async Task<ServiceResult> CaptureAsync(int orderId, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult.Fail("決済情報が見つかりません。");
        if (!payment.CanCapture) return ServiceResult.Fail($"売上を確定できる状態ではありません（現在: {PaymentDisplay.StatusName(payment.Status)}）。");

        var gateway = gateways.Resolve(payment.ProviderCode);
        var result = await gateway.CaptureAsync(new GatewayCaptureRequest
        {
            ProviderPaymentId = payment.ProviderPaymentId!,
            Amount = payment.Amount,
            IdempotencyKey = $"capture-{payment.Order!.OrderNo}",
        }, ct);

        ApplyResult(payment, result);
        AddTransaction(payment, PaymentTransactionType.Capture, result, actor);
        await db.SaveChangesAsync(ct);

        return result.Succeeded
            ? ServiceResult.Ok()
            : ServiceResult.Fail(result.Message ?? "売上の確定に失敗しました。");
    }

    /// <summary>与信を取り消す。</summary>
    public async Task<ServiceResult> VoidAsync(int orderId, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult.Fail("決済情報が見つかりません。");
        if (!payment.CanVoid) return ServiceResult.Fail($"与信を取り消せる状態ではありません（現在: {PaymentDisplay.StatusName(payment.Status)}）。");

        var gateway = gateways.Resolve(payment.ProviderCode);
        var result = await gateway.VoidAsync(new GatewayVoidRequest
        {
            ProviderPaymentId = payment.ProviderPaymentId!,
            IdempotencyKey = $"void-{payment.Order!.OrderNo}",
        }, ct);

        ApplyResult(payment, result);
        AddTransaction(payment, PaymentTransactionType.Void, result, actor);
        await db.SaveChangesAsync(ct);

        return result.Succeeded
            ? ServiceResult.Ok()
            : ServiceResult.Fail(result.Message ?? "与信の取り消しに失敗しました。");
    }

    /// <summary>返金する。金額を指定すると一部返金になる。</summary>
    public async Task<ServiceResult> RefundAsync(
        int orderId, decimal amount, string? reason, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult.Fail("決済情報が見つかりません。");
        if (!payment.CanRefund) return ServiceResult.Fail($"返金できる状態ではありません（現在: {PaymentDisplay.StatusName(payment.Status)}）。");
        if (amount <= 0) return ServiceResult.Fail("返金額を入力してください。");
        if (amount > payment.RefundableAmount)
            return ServiceResult.Fail($"返金可能額を超えています（返金可能額 {payment.RefundableAmount:N0} 円）。");

        var gateway = gateways.Resolve(payment.ProviderCode);
        var sequence = await db.PaymentTransactions
            .CountAsync(t => t.PaymentId == payment.Id && t.Type == PaymentTransactionType.Refund, ct) + 1;

        var result = await gateway.RefundAsync(new GatewayRefundRequest
        {
            ProviderPaymentId = payment.ProviderPaymentId!,
            Amount = amount,
            Reason = reason,
            IdempotencyKey = $"refund-{payment.Order!.OrderNo}-{sequence}",
        }, ct);

        ApplyResult(payment, result);
        if (result.Succeeded) payment.RefundedAmount = Math.Min(payment.CapturedAmount, payment.RefundedAmount + amount);
        AddTransaction(payment, PaymentTransactionType.Refund, result, actor);
        await db.SaveChangesAsync(ct);

        return result.Succeeded
            ? ServiceResult.Ok()
            : ServiceResult.Fail(result.Message ?? "返金に失敗しました。");
    }

    /// <summary>
    /// 銀行振込・代金引換など、決済代行会社を介さない支払いの入金を記録する。
    /// </summary>
    public async Task<ServiceResult> MarkOfflinePaidAsync(int orderId, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult.Fail("決済情報が見つかりません。");
        if (payment.Type is PaymentType.CardOnline or PaymentType.ConvenienceStore)
            return ServiceResult.Fail("オンライン決済のため、入金の手動記録は行えません。");
        if (payment.Status == PaymentStatus.Captured) return ServiceResult.Ok();

        payment.Status = PaymentStatus.Captured;
        payment.CapturedAmount = payment.Amount;
        payment.CapturedAt = DateTime.Now;
        payment.UpdatedAt = DateTime.Now;

        db.PaymentTransactions.Add(new PaymentTransaction
        {
            PaymentId = payment.Id,
            Type = PaymentTransactionType.Capture,
            Amount = payment.Amount,
            Succeeded = true,
            ResultCode = "offline_paid",
            Message = "入金を確認しました（決済代行会社を経由しない支払い）。",
            CreatedBy = actor,
        });

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>
    /// 注文のキャンセル・返金にあわせて決済側を清算する。
    /// 与信のみなら取消、売上確定済みなら全額返金を行う。
    /// </summary>
    public async Task<ServiceResult> SettleForCancellationAsync(int orderId, string actor, CancellationToken ct = default)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment is null) return ServiceResult.Ok();

        switch (payment.Status)
        {
            case PaymentStatus.Authorized:
            case PaymentStatus.RequiresAction:
            case PaymentStatus.AwaitingPayment when payment.Type == PaymentType.ConvenienceStore:
                return await VoidOrMarkAsync(payment, actor, ct);

            case PaymentStatus.Captured:
            case PaymentStatus.PartiallyRefunded:
                if (payment.Type is PaymentType.CardOnline or PaymentType.ConvenienceStore)
                    return await RefundAsync(orderId, payment.RefundableAmount, "注文のキャンセル", actor, ct);

                // 銀行振込・代金引換は決済代行会社を経由しないため、返金は別途対応する。
                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAmount = payment.CapturedAmount;
                payment.RefundedAt = DateTime.Now;
                payment.UpdatedAt = DateTime.Now;
                db.PaymentTransactions.Add(new PaymentTransaction
                {
                    PaymentId = payment.Id,
                    Type = PaymentTransactionType.Refund,
                    Amount = payment.CapturedAmount,
                    Succeeded = true,
                    ResultCode = "offline_refund",
                    Message = "返金対象として記録しました。実際の返金手続きは別途行ってください。",
                    CreatedBy = actor,
                });
                await db.SaveChangesAsync(ct);
                return ServiceResult.Ok();

            default:
                // 未決済・失敗済みなら決済側で行うことはない。
                if (payment.Status is PaymentStatus.Pending or PaymentStatus.AwaitingPayment or PaymentStatus.NotRequired)
                {
                    payment.Status = PaymentStatus.Voided;
                    payment.VoidedAt = DateTime.Now;
                    payment.UpdatedAt = DateTime.Now;
                    await db.SaveChangesAsync(ct);
                }
                return ServiceResult.Ok();
        }
    }

    /// <summary>決済代行会社からの通知（Webhook）を処理する。</summary>
    public async Task<ServiceResult> HandleWebhookAsync(
        string providerCode, string payload, string? signature, CancellationToken ct = default)
    {
        var signatureValid = WebhookSignature.Verify(payload, signature, options.WebhookSecret);

        WebhookEnvelope? envelope = null;
        try
        {
            envelope = JsonSerializer.Deserialize<WebhookEnvelope>(payload,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
        }
        catch (JsonException)
        {
            // 解析できない本文も記録は残す。
        }

        var record = new PaymentWebhookEvent
        {
            ProviderCode = providerCode,
            EventId = envelope?.Id ?? $"unparsable-{Guid.NewGuid():N}",
            EventType = envelope?.Type ?? "unknown",
            PayloadJson = payload.Length <= 2000 ? payload : payload[..2000],
            SignatureValid = signatureValid,
        };

        if (!signatureValid)
        {
            record.Result = "署名が一致しないため破棄しました。";
            db.PaymentWebhookEvents.Add(record);
            await db.SaveChangesAsync(ct);
            logger.LogWarning("署名が一致しない通知を受信しました。provider={Provider}", providerCode);
            return ServiceResult.Fail("署名が一致しません。");
        }

        if (envelope is null || string.IsNullOrEmpty(envelope.Id))
        {
            record.Result = "本文を解析できませんでした。";
            db.PaymentWebhookEvents.Add(record);
            await db.SaveChangesAsync(ct);
            return ServiceResult.Fail("通知の本文を解析できませんでした。");
        }

        // 同じ通知が再送されても二重に処理しない。
        // 受信記録は (決済代行会社, 通知 ID) で一意にしてあるため、行を増やさず既存の記録に印を付ける。
        var already = await db.PaymentWebhookEvents
            .FirstOrDefaultAsync(e => e.ProviderCode == providerCode && e.EventId == envelope.Id, ct);
        if (already is not null)
        {
            already.Result = $"再送を受信しました（{DateTime.Now:yyyy/MM/dd HH:mm:ss}）。処理済みのため読み飛ばしました。";
            await db.SaveChangesAsync(ct);
            logger.LogInformation("受信済みの決済通知を読み飛ばしました。provider={Provider} event={EventId}", providerCode, envelope.Id);
            return ServiceResult.Ok();
        }

        var providerPaymentId = envelope.Data?.PaymentId;
        var payment = providerPaymentId is null
            ? null
            : await db.Payments.Include(p => p.Order)
                .FirstOrDefaultAsync(p => p.ProviderPaymentId == providerPaymentId, ct);

        if (payment is null)
        {
            record.Result = "該当する決済が見つかりませんでした。";
            db.PaymentWebhookEvents.Add(record);
            await db.SaveChangesAsync(ct);
            return ServiceResult.Fail("該当する決済が見つかりません。");
        }

        record.PaymentId = payment.Id;

        switch (envelope.Type)
        {
            case "payment.captured":
                if (payment.Status is PaymentStatus.AwaitingPayment or PaymentStatus.Authorized)
                {
                    payment.Status = PaymentStatus.Captured;
                    payment.CapturedAmount = envelope.Data?.Amount ?? payment.Amount;
                    payment.CapturedAt = DateTime.Now;
                    payment.UpdatedAt = DateTime.Now;

                    db.PaymentTransactions.Add(new PaymentTransaction
                    {
                        PaymentId = payment.Id,
                        Type = PaymentTransactionType.Webhook,
                        Amount = payment.CapturedAmount,
                        Succeeded = true,
                        ResultCode = envelope.Type,
                        Message = "決済代行会社から入金通知を受信しました。",
                        ResponseJson = record.PayloadJson,
                        CreatedBy = $"webhook:{providerCode}",
                    });

                    await MarkOrderPaidAsync(payment.Order!, $"webhook:{providerCode}", "入金通知を受信しました。", ct);
                    record.Result = "入金として反映しました。";
                }
                else
                {
                    record.Result = $"決済の状態が {PaymentDisplay.StatusName(payment.Status)} のため反映しませんでした。";
                }
                break;

            case "payment.failed":
                payment.Status = PaymentStatus.Failed;
                payment.FailureCode = envelope.Data?.Status ?? "failed";
                payment.FailureMessage = "決済代行会社から失敗の通知を受信しました。";
                payment.UpdatedAt = DateTime.Now;
                record.Result = "決済失敗として反映しました。";
                break;

            case "payment.expired":
                payment.Status = PaymentStatus.Expired;
                payment.UpdatedAt = DateTime.Now;
                record.Result = "支払期限切れとして反映しました。";
                break;

            default:
                record.Result = $"未対応の通知種別のため記録のみ行いました（{envelope.Type}）。";
                break;
        }

        record.Processed = true;
        record.ProcessedAt = DateTime.Now;
        db.PaymentWebhookEvents.Add(record);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    // ---------------- 参照 ----------------

    /// <summary>注文に紐づく決済を取引履歴つきで取得する。</summary>
    public Task<Payment?> GetByOrderAsync(int orderId, CancellationToken ct = default)
        => db.Payments.AsNoTracking()
            .Include(p => p.Transactions.OrderByDescending(t => t.Id))
            .FirstOrDefaultAsync(p => p.OrderId == orderId, ct);

    /// <summary>決済を検索する（管理画面用）。</summary>
    public async Task<PagedResult<Payment>> SearchAsync(
        string? keyword, PaymentStatus? status, PaymentType? type, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Payments.AsNoTracking().Include(p => p.Order).AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(p => p.Order!.OrderNo.Contains(kw)
                             || (p.ProviderPaymentId != null && p.ProviderPaymentId.Contains(kw))
                             || (p.PaymentSlipNo != null && p.PaymentSlipNo.Contains(kw)));
        }
        if (status is { } s) q = q.Where(p => p.Status == s);
        if (type is { } t) q = q.Where(p => p.Type == t);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<Payment> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    /// <summary>受信した通知の一覧（管理画面用）。</summary>
    public Task<List<PaymentWebhookEvent>> GetWebhookEventsAsync(int take, CancellationToken ct = default)
        => db.PaymentWebhookEvents.AsNoTracking()
            .OrderByDescending(e => e.Id).Take(take).ToListAsync(ct);

    /// <summary>売上確定のタイミング設定を読む。</summary>
    public async Task<PaymentCaptureMode> GetCaptureModeAsync(CancellationToken ct = default)
    {
        var raw = await settings.GetStringAsync(KeyCaptureMode, nameof(PaymentCaptureMode.OnShipment), ct);
        return Enum.TryParse<PaymentCaptureMode>(raw, ignoreCase: true, out var mode)
            ? mode
            : PaymentCaptureMode.OnShipment;
    }

    /// <summary>接続中の決済代行会社の表示名。</summary>
    public string GatewayDisplayName => gateways.Default.DisplayName;

    // ---------------- 内部処理 ----------------

    private async Task<ServiceResult> VoidOrMarkAsync(Payment payment, string actor, CancellationToken ct)
    {
        if (payment.ProviderPaymentId is null)
        {
            payment.Status = PaymentStatus.Voided;
            payment.VoidedAt = DateTime.Now;
            payment.UpdatedAt = DateTime.Now;
            await db.SaveChangesAsync(ct);
            return ServiceResult.Ok();
        }

        var gateway = gateways.Resolve(payment.ProviderCode);
        var result = await gateway.VoidAsync(new GatewayVoidRequest
        {
            ProviderPaymentId = payment.ProviderPaymentId,
            IdempotencyKey = $"void-{payment.Order!.OrderNo}",
        }, ct);

        ApplyResult(payment, result);
        payment.ActionToken = null;
        payment.ActionUrl = null;
        AddTransaction(payment, PaymentTransactionType.Void, result, actor);
        await db.SaveChangesAsync(ct);

        return result.Succeeded
            ? ServiceResult.Ok()
            : ServiceResult.Fail(result.Message ?? "与信の取り消しに失敗しました。");
    }

    /// <summary>決済代行会社の応答を決済レコードへ反映する。</summary>
    private static void ApplyResult(Payment payment, GatewayResult result)
    {
        payment.UpdatedAt = DateTime.Now;

        if (result.ProviderPaymentId is not null) payment.ProviderPaymentId = result.ProviderPaymentId;
        if (result.CardBrand is not null) payment.CardBrand = result.CardBrand;
        if (result.CardLast4 is not null) payment.CardLast4 = result.CardLast4;
        if (result.SlipNo is not null) payment.PaymentSlipNo = result.SlipNo;
        if (result.SlipStore is not null) payment.PaymentSlipStore = result.SlipStore;
        if (result.ExpiresAt is not null) payment.ExpiresAt = result.ExpiresAt;

        if (!result.Succeeded)
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureCode = result.Code;
            payment.FailureMessage = Trim(result.Message, 200);
            return;
        }

        payment.FailureCode = null;
        payment.FailureMessage = null;
        payment.Status = result.Status;

        switch (result.Status)
        {
            case PaymentStatus.RequiresAction:
                payment.ActionUrl = result.ActionUrl;
                payment.ActionToken = ExtractToken(result.ActionUrl);
                break;
            case PaymentStatus.Authorized:
                payment.AuthorizedAt ??= DateTime.Now;
                break;
            case PaymentStatus.Captured:
                payment.AuthorizedAt ??= DateTime.Now;
                payment.CapturedAt ??= DateTime.Now;
                payment.CapturedAmount = result.Amount > 0 ? result.Amount : payment.Amount;
                break;
            case PaymentStatus.Refunded:
            case PaymentStatus.PartiallyRefunded:
                payment.RefundedAt = DateTime.Now;
                break;
            case PaymentStatus.Voided:
                payment.VoidedAt = DateTime.Now;
                break;
        }
    }

    private static void AddTransaction(Payment payment, PaymentTransactionType type, GatewayResult result, string actor)
    {
        payment.Transactions.Add(new PaymentTransaction
        {
            Type = type,
            Amount = result.Amount,
            Succeeded = result.Succeeded,
            ProviderTransactionId = result.ProviderTransactionId,
            ResultCode = Trim(result.Code, 40),
            Message = Trim(result.Message, 200),
            RequestJson = Trim(result.RequestJson, 2000),
            ResponseJson = Trim(result.ResponseJson, 2000),
            CreatedBy = actor,
        });
    }

    /// <summary>注文を入金確認済みへ進める。既に進んでいる場合は何もしない。</summary>
    private async Task MarkOrderPaidAsync(Order order, string actor, string note, CancellationToken ct)
    {
        if (order.Status != OrderStatus.Pending) return;

        var from = order.Status;
        order.Status = OrderStatus.Paid;
        order.PaidAt = DateTime.Now;

        db.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            FromStatus = from,
            ToStatus = OrderStatus.Paid,
            ChangedBy = actor,
            Note = note,
        });

        await Task.CompletedTask;
    }

    private static string? ExtractToken(string? actionUrl)
        => string.IsNullOrEmpty(actionUrl) ? null : actionUrl[(actionUrl.LastIndexOf('/') + 1)..];

    private static string? Trim(string? value, int max)
        => value is null ? null : value.Length <= max ? value : value[..max];

    /// <summary>通知本文の共通部分。</summary>
    private sealed class WebhookEnvelope
    {
        public string? Id { get; set; }
        public string? Type { get; set; }
        public DateTime? CreatedAt { get; set; }
        public WebhookData? Data { get; set; }

        internal sealed class WebhookData
        {
            public string? PaymentId { get; set; }
            public string? OrderNo { get; set; }
            public string? Status { get; set; }
            public decimal? Amount { get; set; }
            public string? SlipNo { get; set; }
        }
    }
}

/// <summary>決済の表示名をまとめる。画面と業務処理で同じ文言を使うため。</summary>
public static class PaymentDisplay
{
    /// <summary>決済状態の日本語名。</summary>
    public static string StatusName(PaymentStatus status) => status switch
    {
        PaymentStatus.NotRequired => "決済不要",
        PaymentStatus.Pending => "未決済",
        PaymentStatus.RequiresAction => "本人認証待ち",
        PaymentStatus.AwaitingPayment => "入金待ち",
        PaymentStatus.Authorized => "与信済",
        PaymentStatus.Captured => "売上確定",
        PaymentStatus.PartiallyRefunded => "一部返金",
        PaymentStatus.Refunded => "返金済",
        PaymentStatus.Voided => "与信取消",
        PaymentStatus.Failed => "決済失敗",
        PaymentStatus.Expired => "期限切れ",
        _ => status.ToString(),
    };

    /// <summary>決済状態に応じたバッジの CSS クラス。</summary>
    public static string StatusBadge(PaymentStatus status) => status switch
    {
        PaymentStatus.Captured or PaymentStatus.NotRequired => "badge-completed",
        PaymentStatus.Authorized => "badge-paid",
        PaymentStatus.RequiresAction or PaymentStatus.AwaitingPayment or PaymentStatus.Pending => "badge-preparing",
        PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded => "badge-refunded",
        PaymentStatus.Failed or PaymentStatus.Expired => "badge-refunded",
        PaymentStatus.Voided => "badge-cancelled",
        _ => "badge-pending",
    };

    /// <summary>決済方式の日本語名。</summary>
    public static string TypeName(PaymentType type) => type switch
    {
        PaymentType.CardOnline => "カード（オンライン）",
        PaymentType.ConvenienceStore => "コンビニ払い",
        PaymentType.BankTransfer => "銀行振込",
        PaymentType.CashOnDelivery => "代金引換",
        _ => type.ToString(),
    };

    /// <summary>取引種別の日本語名。</summary>
    public static string TransactionTypeName(PaymentTransactionType type) => type switch
    {
        PaymentTransactionType.Authorize => "与信",
        PaymentTransactionType.Capture => "売上確定",
        PaymentTransactionType.Void => "与信取消",
        PaymentTransactionType.Refund => "返金",
        PaymentTransactionType.ThreeDSecure => "本人認証",
        PaymentTransactionType.Webhook => "通知受信",
        PaymentTransactionType.Issue => "払込票発行",
        _ => type.ToString(),
    };
}
