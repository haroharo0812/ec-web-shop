namespace EcShop.Core.Payments;

/// <summary>
/// 登録されている決済代行会社の連携口をまとめて保持し、コードで引けるようにする。
/// 決済代行会社を増やす場合は <see cref="IPaymentGateway"/> の実装を追加して登録するだけでよい。
/// </summary>
public class PaymentGatewayRegistry(IEnumerable<IPaymentGateway> gateways)
{
    private readonly IReadOnlyList<IPaymentGateway> _gateways = gateways.ToList();

    /// <summary>登録されているすべての連携口。</summary>
    public IReadOnlyList<IPaymentGateway> All => _gateways;

    /// <summary>既定の連携口。支払方法に決済代行会社が指定されていない場合に使う。</summary>
    public IPaymentGateway Default => _gateways.Count > 0
        ? _gateways[0]
        : throw new InvalidOperationException("決済代行会社の連携口が 1 つも登録されていません。");

    /// <summary>コードから連携口を探す。見つからなければ既定を返す。</summary>
    public IPaymentGateway Resolve(string? providerCode)
    {
        if (string.IsNullOrWhiteSpace(providerCode)) return Default;

        return _gateways.FirstOrDefault(g =>
            string.Equals(g.ProviderCode, providerCode, StringComparison.OrdinalIgnoreCase)) ?? Default;
    }
}
