using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EcShop.Core.Enums;
using Microsoft.Extensions.Logging;

namespace EcShop.Core.Payments;

/// <summary>
/// REST API で決済代行会社に接続する実装。
/// <para>
/// 実際の決済代行会社は、いずれも「JSON を POST し、決済 ID と状態が返る」という形をとる。
/// この実装はその一般的な形に合わせてあり、接続先・API キー・項目名を変えれば
/// 他社の API にも寄せられる。既定では本システムに同梱した疑似決済会社の
/// REST エンドポイント（/sandbox-psp）を呼ぶ。
/// </para>
/// </summary>
public class RestPaymentGateway(HttpClient http, ILogger<RestPaymentGateway> logger) : IPaymentGateway
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <inheritdoc />
    public string ProviderCode => SandboxPaymentProcessor.Provider;

    /// <inheritdoc />
    public string DisplayName => $"SandboxPay（REST 接続・{http.BaseAddress}）";

    /// <inheritdoc />
    public Task<GatewayResult> AuthorizeAsync(GatewayAuthorizeRequest request, CancellationToken ct = default)
        => SendAsync("v1/payments", new
        {
            order_no = request.OrderNo,
            amount = request.Amount,
            currency = request.Currency,
            capture = request.CaptureImmediately,
            return_url = request.ReturnUrl,
            customer_email = request.CustomerEmail,
            card = new
            {
                number = request.Card.DigitsOnly,
                exp_month = request.Card.ExpiryMonth,
                exp_year = request.Card.ExpiryYear,
                cvc = request.Card.SecurityCode,
                holder = request.Card.HolderName,
            },
        }, request.IdempotencyKey, MaskCard(request), ct);

    /// <inheritdoc />
    public Task<GatewayResult> CaptureAsync(GatewayCaptureRequest request, CancellationToken ct = default)
        => SendAsync($"v1/payments/{request.ProviderPaymentId}/capture",
            new { amount = request.Amount }, request.IdempotencyKey, null, ct);

    /// <inheritdoc />
    public Task<GatewayResult> VoidAsync(GatewayVoidRequest request, CancellationToken ct = default)
        => SendAsync($"v1/payments/{request.ProviderPaymentId}/void",
            new { }, request.IdempotencyKey, null, ct);

    /// <inheritdoc />
    public Task<GatewayResult> RefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
        => SendAsync($"v1/payments/{request.ProviderPaymentId}/refund",
            new { amount = request.Amount, reason = request.Reason }, request.IdempotencyKey, null, ct);

    /// <inheritdoc />
    public Task<GatewayResult> IssueSlipAsync(GatewayIssueSlipRequest request, CancellationToken ct = default)
        => SendAsync("v1/slips", new
        {
            order_no = request.OrderNo,
            amount = request.Amount,
            customer_name = request.CustomerName,
            expires_at = request.ExpiresAt,
        }, request.IdempotencyKey, null, ct);

    /// <inheritdoc />
    public Task<GatewayResult> ConfirmThreeDSecureAsync(GatewayThreeDSecureRequest request, CancellationToken ct = default)
        => SendAsync("v1/three-d-secure/confirm",
            new { token = request.Token, approved = request.Approved }, Guid.NewGuid().ToString("N"), null, ct);

    /// <summary>決済代行会社へ 1 回の要求を送り、結果を共通の形へ詰め替える。</summary>
    private async Task<GatewayResult> SendAsync(
        string path, object body, string idempotencyKey, string? maskedRequestJson, CancellationToken ct)
    {
        // 記録用の要求内容。カード番号は決して残さない。
        var requestJson = maskedRequestJson ?? JsonSerializer.Serialize(body, JsonOptions);

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(body, options: JsonOptions),
            };
            message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);

            using var response = await http.SendAsync(message, ct);
            var responseJson = await response.Content.ReadAsStringAsync(ct);

            PspResponse? dto = null;
            try
            {
                dto = JsonSerializer.Deserialize<PspResponse>(responseJson, JsonOptions);
            }
            catch (JsonException)
            {
                // 解析できない応答は下でまとめて失敗として扱う。
            }

            if (!response.IsSuccessStatusCode || dto is null)
            {
                logger.LogWarning("決済代行会社が失敗を返しました。path={Path} status={Status}", path, (int)response.StatusCode);
                return GatewayResult.Fail(
                    dto?.Code ?? "gateway_error",
                    dto?.Message ?? "決済代行会社との通信でエラーが発生しました。",
                    requestJson, Truncate(responseJson));
            }

            var status = ParseStatus(dto.Status);
            var succeeded = status is not (PaymentStatus.Failed or PaymentStatus.Expired);

            return new GatewayResult
            {
                Succeeded = succeeded,
                Status = status,
                ProviderPaymentId = dto.Id,
                ProviderTransactionId = dto.TransactionId,
                Code = dto.Code,
                Message = dto.Message,
                ActionUrl = dto.ActionUrl,
                CardBrand = dto.Card?.Brand,
                CardLast4 = dto.Card?.Last4,
                SlipNo = dto.Slip?.No,
                SlipStore = dto.Slip?.Store,
                ExpiresAt = dto.ExpiresAt,
                Amount = dto.Amount ?? 0m,
                RequestJson = requestJson,
                ResponseJson = Truncate(responseJson),
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("決済代行会社への要求がタイムアウトしました。path={Path}", path);
            return GatewayResult.Fail("timeout", "決済代行会社からの応答がありませんでした。時間をおいてお試しください。", requestJson);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "決済代行会社へ接続できませんでした。path={Path}", path);
            return GatewayResult.Fail("network_error", "決済代行会社へ接続できませんでした。時間をおいてお試しください。", requestJson);
        }
    }

    /// <summary>要求の記録用に、カード番号とセキュリティコードを取り除いた内容を作る。</summary>
    private static string MaskCard(GatewayAuthorizeRequest request)
    {
        var digits = request.Card.DigitsOnly;
        return JsonSerializer.Serialize(new
        {
            order_no = request.OrderNo,
            amount = request.Amount,
            currency = request.Currency,
            capture = request.CaptureImmediately,
            card = new
            {
                brand = CardValidator.DetectBrand(digits),
                last4 = digits.Length >= 4 ? digits[^4..] : null,
                exp = $"{request.Card.ExpiryMonth:D2}/{request.Card.ExpiryYear}",
            },
        }, JsonOptions);
    }

    private static string Truncate(string value) => value.Length <= 1900 ? value : value[..1900] + "…";

    private static PaymentStatus ParseStatus(string? status) => status switch
    {
        "requires_action" => PaymentStatus.RequiresAction,
        "awaiting_payment" => PaymentStatus.AwaitingPayment,
        "authorized" => PaymentStatus.Authorized,
        "captured" => PaymentStatus.Captured,
        "partially_refunded" => PaymentStatus.PartiallyRefunded,
        "refunded" => PaymentStatus.Refunded,
        "voided" => PaymentStatus.Voided,
        "expired" => PaymentStatus.Expired,
        _ => PaymentStatus.Failed,
    };

    /// <summary>決済代行会社の応答本文。</summary>
    private sealed class PspResponse
    {
        public string? Id { get; set; }
        public string? TransactionId { get; set; }
        public string? Status { get; set; }
        public string? Code { get; set; }
        public string? Message { get; set; }
        public string? ActionUrl { get; set; }
        public decimal? Amount { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public CardDto? Card { get; set; }
        public SlipDto? Slip { get; set; }

        internal sealed class CardDto
        {
            public string? Brand { get; set; }
            public string? Last4 { get; set; }
        }

        internal sealed class SlipDto
        {
            public string? No { get; set; }
            public string? Store { get; set; }
        }
    }
}
