using System.Security.Cryptography;
using System.Text;

namespace EcShop.Core.Payments;

/// <summary>
/// 決済代行会社からの通知（Webhook）の署名。
/// 本文と共有シークレットから HMAC-SHA256 を計算し、送信側と受信側で突き合わせる。
/// これにより、通知を装った偽のリクエストで注文を入金済みにされることを防ぐ。
/// </summary>
public static class WebhookSignature
{
    /// <summary>署名を載せる HTTP ヘッダー名。</summary>
    public const string HeaderName = "X-Sandboxpay-Signature";

    /// <summary>本文とシークレットから署名を計算する。</summary>
    public static string Compute(string payload, string secret)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentException.ThrowIfNullOrEmpty(secret);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>受信した署名が正しいか、比較時間が一定になる方法で確認する。</summary>
    public static bool Verify(string payload, string? signature, string secret)
    {
        if (string.IsNullOrEmpty(signature)) return false;

        var expected = Compute(payload, secret);
        if (expected.Length != signature.Length) return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(signature));
    }
}
