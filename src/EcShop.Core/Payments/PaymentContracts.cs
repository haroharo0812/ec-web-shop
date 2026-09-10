using EcShop.Core.Enums;

namespace EcShop.Core.Payments;

/// <summary>
/// 購入者が入力したカード情報。
/// この型はメモリ上でのみ扱い、データベースにもログにも保存しない。
/// 保存してよいのは決済代行会社が返すブランドと下 4 桁だけ。
/// </summary>
/// <param name="Number">カード番号（ハイフン・空白は取り除いてから渡す）。</param>
/// <param name="ExpiryMonth">有効期限（月）。</param>
/// <param name="ExpiryYear">有効期限（西暦 4 桁）。</param>
/// <param name="SecurityCode">セキュリティコード。</param>
/// <param name="HolderName">名義人。</param>
public sealed record CardInput(string Number, int ExpiryMonth, int ExpiryYear, string SecurityCode, string? HolderName)
{
    /// <summary>数字以外を取り除いたカード番号。</summary>
    public string DigitsOnly => new(Number.Where(char.IsDigit).ToArray());
}

/// <summary>与信（オーソリ）の要求。</summary>
public sealed class GatewayAuthorizeRequest
{
    /// <summary>加盟店側の注文番号。決済代行会社の管理画面で突き合わせるために送る。</summary>
    public required string OrderNo { get; init; }
    /// <summary>請求金額。</summary>
    public required decimal Amount { get; init; }
    /// <summary>通貨。</summary>
    public string Currency { get; init; } = "JPY";
    /// <summary>カード情報。</summary>
    public required CardInput Card { get; init; }
    /// <summary>冪等キー。同じキーの再送には同じ結果を返してもらう。</summary>
    public required string IdempotencyKey { get; init; }
    /// <summary>与信と同時に売上も確定するか。</summary>
    public bool CaptureImmediately { get; init; }
    /// <summary>3-D セキュア認証後に購入者を戻す URL。</summary>
    public string? ReturnUrl { get; init; }
    /// <summary>購入者のメールアドレス（決済代行会社側の照会用）。</summary>
    public string? CustomerEmail { get; init; }
}

/// <summary>売上確定の要求。</summary>
public sealed class GatewayCaptureRequest
{
    /// <summary>決済代行会社側の決済 ID。</summary>
    public required string ProviderPaymentId { get; init; }
    /// <summary>確定する金額。</summary>
    public required decimal Amount { get; init; }
    /// <summary>冪等キー。</summary>
    public required string IdempotencyKey { get; init; }
}

/// <summary>与信取消の要求。</summary>
public sealed class GatewayVoidRequest
{
    /// <summary>決済代行会社側の決済 ID。</summary>
    public required string ProviderPaymentId { get; init; }
    /// <summary>冪等キー。</summary>
    public required string IdempotencyKey { get; init; }
}

/// <summary>返金の要求。</summary>
public sealed class GatewayRefundRequest
{
    /// <summary>決済代行会社側の決済 ID。</summary>
    public required string ProviderPaymentId { get; init; }
    /// <summary>返金する金額。</summary>
    public required decimal Amount { get; init; }
    /// <summary>返金理由。</summary>
    public string? Reason { get; init; }
    /// <summary>冪等キー。</summary>
    public required string IdempotencyKey { get; init; }
}

/// <summary>コンビニ払いの払込票発行の要求。</summary>
public sealed class GatewayIssueSlipRequest
{
    /// <summary>加盟店側の注文番号。</summary>
    public required string OrderNo { get; init; }
    /// <summary>請求金額。</summary>
    public required decimal Amount { get; init; }
    /// <summary>支払者氏名。</summary>
    public required string CustomerName { get; init; }
    /// <summary>支払期限。</summary>
    public required DateTime ExpiresAt { get; init; }
    /// <summary>冪等キー。</summary>
    public required string IdempotencyKey { get; init; }
}

/// <summary>3-D セキュア認証の結果を決済代行会社へ通知する要求。</summary>
public sealed class GatewayThreeDSecureRequest
{
    /// <summary>認証用のワンタイムトークン。</summary>
    public required string Token { get; init; }
    /// <summary>購入者が認証に成功したか。</summary>
    public required bool Approved { get; init; }
}

/// <summary>決済代行会社からの応答。</summary>
public sealed class GatewayResult
{
    /// <summary>要求が成功したか。</summary>
    public bool Succeeded { get; init; }
    /// <summary>応答後の決済状態。</summary>
    public PaymentStatus Status { get; init; }
    /// <summary>決済代行会社側の決済 ID。</summary>
    public string? ProviderPaymentId { get; init; }
    /// <summary>この操作の取引 ID。</summary>
    public string? ProviderTransactionId { get; init; }
    /// <summary>結果コード（approved / card_declined など）。</summary>
    public string? Code { get; init; }
    /// <summary>購入者に見せられる日本語メッセージ。</summary>
    public string? Message { get; init; }
    /// <summary>購入者を遷移させる URL（3-D セキュアなど）。</summary>
    public string? ActionUrl { get; init; }
    /// <summary>カードブランド。</summary>
    public string? CardBrand { get; init; }
    /// <summary>カード番号の下 4 桁。</summary>
    public string? CardLast4 { get; init; }
    /// <summary>コンビニ払いの払込票番号。</summary>
    public string? SlipNo { get; init; }
    /// <summary>コンビニ払いの支払先。</summary>
    public string? SlipStore { get; init; }
    /// <summary>与信期限または支払期限。</summary>
    public DateTime? ExpiresAt { get; init; }
    /// <summary>この操作で動いた金額。</summary>
    public decimal Amount { get; init; }
    /// <summary>送信内容（秘匿情報はマスク済み）。</summary>
    public string RequestJson { get; init; } = "{}";
    /// <summary>受信内容。</summary>
    public string ResponseJson { get; init; } = "{}";

    /// <summary>失敗した結果を作る。</summary>
    public static GatewayResult Fail(string code, string message, string requestJson = "{}", string responseJson = "{}")
        => new()
        {
            Succeeded = false,
            Status = PaymentStatus.Failed,
            Code = code,
            Message = message,
            RequestJson = requestJson,
            ResponseJson = responseJson,
        };
}

/// <summary>
/// 決済代行会社との連携口。実際の決済代行会社を使う場合は、この実装を差し替えるだけでよい。
/// </summary>
public interface IPaymentGateway
{
    /// <summary>この実装が扱う決済代行会社のコード。</summary>
    string ProviderCode { get; }

    /// <summary>管理画面に出す表示名。</summary>
    string DisplayName { get; }

    /// <summary>与信を取得する。</summary>
    Task<GatewayResult> AuthorizeAsync(GatewayAuthorizeRequest request, CancellationToken ct = default);

    /// <summary>売上を確定する。</summary>
    Task<GatewayResult> CaptureAsync(GatewayCaptureRequest request, CancellationToken ct = default);

    /// <summary>与信を取り消す。</summary>
    Task<GatewayResult> VoidAsync(GatewayVoidRequest request, CancellationToken ct = default);

    /// <summary>返金する。</summary>
    Task<GatewayResult> RefundAsync(GatewayRefundRequest request, CancellationToken ct = default);

    /// <summary>コンビニ払いの払込票を発行する。</summary>
    Task<GatewayResult> IssueSlipAsync(GatewayIssueSlipRequest request, CancellationToken ct = default);

    /// <summary>3-D セキュア認証の結果を反映する。</summary>
    Task<GatewayResult> ConfirmThreeDSecureAsync(GatewayThreeDSecureRequest request, CancellationToken ct = default);
}
