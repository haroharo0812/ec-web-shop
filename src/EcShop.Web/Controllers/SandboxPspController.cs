using System.Text.Json.Serialization;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Controllers;

/// <summary>
/// 疑似決済会社「SandboxPay」の REST API。
/// <para>
/// 本番環境では決済代行会社が提供するエンドポイントにあたる。
/// <c>appsettings.json</c> の <c>Payments:Transport</c> を <c>rest</c> にすると、
/// 本システムはこのエンドポイントを HTTP で呼びに行くようになり、
/// 実際の決済代行会社と同じ経路（HTTP・API キー・冪等キー）で動作を確認できる。
/// </para>
/// </summary>
[ApiController]
[Route("sandbox-psp/v1")]
public class SandboxPspController(SandboxPaymentProcessor processor, PaymentOptions options) : ControllerBase
{
    /// <summary>与信を取得する。</summary>
    [HttpPost("payments")]
    public async Task<IActionResult> Authorize([FromBody] AuthorizeBody body, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.AuthorizeAsync(new GatewayAuthorizeRequest
        {
            OrderNo = body.OrderNo ?? "",
            Amount = body.Amount,
            Currency = body.Currency ?? "JPY",
            CaptureImmediately = body.Capture,
            ReturnUrl = body.ReturnUrl,
            CustomerEmail = body.CustomerEmail,
            IdempotencyKey = IdempotencyKey(),
            Card = new CardInput(
                body.Card?.Number ?? "",
                body.Card?.ExpMonth ?? 0,
                body.Card?.ExpYear ?? 0,
                body.Card?.Cvc ?? "",
                body.Card?.Holder),
        }, ct);

        return Respond(result);
    }

    /// <summary>売上を確定する。</summary>
    [HttpPost("payments/{id}/capture")]
    public async Task<IActionResult> Capture(string id, [FromBody] AmountBody body, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.CaptureAsync(new GatewayCaptureRequest
        {
            ProviderPaymentId = id,
            Amount = body.Amount,
            IdempotencyKey = IdempotencyKey(),
        }, ct);

        return Respond(result);
    }

    /// <summary>与信を取り消す。</summary>
    [HttpPost("payments/{id}/void")]
    public async Task<IActionResult> Void(string id, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.VoidAsync(new GatewayVoidRequest
        {
            ProviderPaymentId = id,
            IdempotencyKey = IdempotencyKey(),
        }, ct);

        return Respond(result);
    }

    /// <summary>返金する。</summary>
    [HttpPost("payments/{id}/refund")]
    public async Task<IActionResult> Refund(string id, [FromBody] RefundBody body, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.RefundAsync(new GatewayRefundRequest
        {
            ProviderPaymentId = id,
            Amount = body.Amount,
            Reason = body.Reason,
            IdempotencyKey = IdempotencyKey(),
        }, ct);

        return Respond(result);
    }

    /// <summary>コンビニ払いの払込票を発行する。</summary>
    [HttpPost("slips")]
    public async Task<IActionResult> IssueSlip([FromBody] SlipBody body, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.IssueSlipAsync(new GatewayIssueSlipRequest
        {
            OrderNo = body.OrderNo ?? "",
            Amount = body.Amount,
            CustomerName = body.CustomerName ?? "",
            ExpiresAt = body.ExpiresAt ?? DateTime.Today.AddDays(7),
            IdempotencyKey = IdempotencyKey(),
        }, ct);

        return Respond(result);
    }

    /// <summary>3-D セキュア認証の結果を受け取る。</summary>
    [HttpPost("three-d-secure/confirm")]
    public async Task<IActionResult> ConfirmThreeDSecure([FromBody] ThreeDSecureBody body, CancellationToken ct)
    {
        if (IsUnauthorized(out var error)) return error!;

        var result = await processor.ConfirmThreeDSecureAsync(new GatewayThreeDSecureRequest
        {
            Token = body.Token ?? "",
            Approved = body.Approved,
        }, ct);

        return Respond(result);
    }

    // ---------------- 共通処理 ----------------

    /// <summary>API キーを確認する。実際の決済代行会社と同様、無効なキーは 401 で返す。</summary>
    private bool IsUnauthorized(out IActionResult? error)
    {
        var header = Request.Headers.Authorization.ToString();
        var expected = $"Bearer {options.ApiKey}";

        if (string.Equals(header, expected, StringComparison.Ordinal))
        {
            error = null;
            return false;
        }

        error = StatusCode(StatusCodes.Status401Unauthorized,
            new { code = "unauthorized", message = "API キーが正しくありません。" });
        return true;
    }

    private string IdempotencyKey()
    {
        var key = Request.Headers["Idempotency-Key"].ToString();
        return string.IsNullOrWhiteSpace(key) ? Guid.NewGuid().ToString("N") : key;
    }

    /// <summary>共通の応答形へ詰め替える。</summary>
    private IActionResult Respond(GatewayResult result)
    {
        var payload = new
        {
            id = result.ProviderPaymentId,
            transaction_id = result.ProviderTransactionId,
            status = StatusText(result.Status),
            code = result.Code,
            message = result.Message,
            action_url = result.ActionUrl,
            amount = result.Amount,
            expires_at = result.ExpiresAt,
            card = result.CardLast4 is null ? null : new { brand = result.CardBrand, last4 = result.CardLast4 },
            slip = result.SlipNo is null ? null : new { no = result.SlipNo, store = result.SlipStore },
        };

        return result.Succeeded
            ? Ok(payload)
            : StatusCode(StatusCodes.Status402PaymentRequired, payload);
    }

    private static string StatusText(PaymentStatus status) => status switch
    {
        PaymentStatus.RequiresAction => "requires_action",
        PaymentStatus.AwaitingPayment => "awaiting_payment",
        PaymentStatus.Authorized => "authorized",
        PaymentStatus.Captured => "captured",
        PaymentStatus.PartiallyRefunded => "partially_refunded",
        PaymentStatus.Refunded => "refunded",
        PaymentStatus.Voided => "voided",
        PaymentStatus.Expired => "expired",
        _ => "failed",
    };

    // ---------------- 受信本文 ----------------

    /// <summary>与信要求の本文。</summary>
    public sealed class AuthorizeBody
    {
        /// <summary>加盟店側の注文番号。</summary>
        [JsonPropertyName("order_no")] public string? OrderNo { get; set; }
        /// <summary>請求金額。</summary>
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        /// <summary>通貨。</summary>
        [JsonPropertyName("currency")] public string? Currency { get; set; }
        /// <summary>与信と同時に売上も確定するか。</summary>
        [JsonPropertyName("capture")] public bool Capture { get; set; }
        /// <summary>認証後の戻り先。</summary>
        [JsonPropertyName("return_url")] public string? ReturnUrl { get; set; }
        /// <summary>購入者のメールアドレス。</summary>
        [JsonPropertyName("customer_email")] public string? CustomerEmail { get; set; }
        /// <summary>カード情報。</summary>
        [JsonPropertyName("card")] public CardBody? Card { get; set; }

        /// <summary>カード情報の本文。</summary>
        public sealed class CardBody
        {
            /// <summary>カード番号。</summary>
            [JsonPropertyName("number")] public string? Number { get; set; }
            /// <summary>有効期限（月）。</summary>
            [JsonPropertyName("exp_month")] public int ExpMonth { get; set; }
            /// <summary>有効期限（年）。</summary>
            [JsonPropertyName("exp_year")] public int ExpYear { get; set; }
            /// <summary>セキュリティコード。</summary>
            [JsonPropertyName("cvc")] public string? Cvc { get; set; }
            /// <summary>名義人。</summary>
            [JsonPropertyName("holder")] public string? Holder { get; set; }
        }
    }

    /// <summary>金額のみを受け取る本文。</summary>
    public sealed class AmountBody
    {
        /// <summary>金額。</summary>
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
    }

    /// <summary>返金要求の本文。</summary>
    public sealed class RefundBody
    {
        /// <summary>返金額。</summary>
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        /// <summary>返金理由。</summary>
        [JsonPropertyName("reason")] public string? Reason { get; set; }
    }

    /// <summary>払込票発行の本文。</summary>
    public sealed class SlipBody
    {
        /// <summary>加盟店側の注文番号。</summary>
        [JsonPropertyName("order_no")] public string? OrderNo { get; set; }
        /// <summary>請求金額。</summary>
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        /// <summary>支払者氏名。</summary>
        [JsonPropertyName("customer_name")] public string? CustomerName { get; set; }
        /// <summary>支払期限。</summary>
        [JsonPropertyName("expires_at")] public DateTime? ExpiresAt { get; set; }
    }

    /// <summary>3-D セキュア確認の本文。</summary>
    public sealed class ThreeDSecureBody
    {
        /// <summary>ワンタイムトークン。</summary>
        [JsonPropertyName("token")] public string? Token { get; set; }
        /// <summary>認証に成功したか。</summary>
        [JsonPropertyName("approved")] public bool Approved { get; set; }
    }
}
