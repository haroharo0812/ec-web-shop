namespace EcShop.Core.Payments;

/// <summary>
/// 疑似決済会社「SandboxPay」と直接（プロセス内で）やり取りする実装。
/// 決済代行会社が配布する SDK を組み込んだ場合に相当する。
/// ネットワークを使わないため、オフラインでも決済連携の全経路を動かせる。
/// </summary>
public class SandboxPaymentGateway(SandboxPaymentProcessor processor) : IPaymentGateway
{
    /// <inheritdoc />
    public string ProviderCode => SandboxPaymentProcessor.Provider;

    /// <inheritdoc />
    public string DisplayName => "SandboxPay（疑似決済会社・プロセス内接続）";

    /// <inheritdoc />
    public Task<GatewayResult> AuthorizeAsync(GatewayAuthorizeRequest request, CancellationToken ct = default)
        => processor.AuthorizeAsync(request, ct);

    /// <inheritdoc />
    public Task<GatewayResult> CaptureAsync(GatewayCaptureRequest request, CancellationToken ct = default)
        => processor.CaptureAsync(request, ct);

    /// <inheritdoc />
    public Task<GatewayResult> VoidAsync(GatewayVoidRequest request, CancellationToken ct = default)
        => processor.VoidAsync(request, ct);

    /// <inheritdoc />
    public Task<GatewayResult> RefundAsync(GatewayRefundRequest request, CancellationToken ct = default)
        => processor.RefundAsync(request, ct);

    /// <inheritdoc />
    public Task<GatewayResult> IssueSlipAsync(GatewayIssueSlipRequest request, CancellationToken ct = default)
        => processor.IssueSlipAsync(request, ct);

    /// <inheritdoc />
    public Task<GatewayResult> ConfirmThreeDSecureAsync(GatewayThreeDSecureRequest request, CancellationToken ct = default)
        => processor.ConfirmThreeDSecureAsync(request, ct);
}
