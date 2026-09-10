using EcShop.Core.Payments;

namespace EcShop.Tests;

/// <summary>カード番号の検査（決済代行会社が行う検査を模したもの）の確認。</summary>
public class CardValidatorTests
{
    [Theory]
    [InlineData("4242424242424242")]
    [InlineData("4000000000000002")]
    [InlineData("5555555555554444")]
    [InlineData("3530111333300000")]
    public void 検査数字が正しいカード番号は通る(string number)
        => Assert.True(CardValidator.IsLuhnValid(number));

    [Theory]
    [InlineData("4242424242424243")]   // 末尾を 1 つずらした番号
    [InlineData("1234567812345678")]
    [InlineData("42424242")]           // 桁数不足
    [InlineData("4242-4242-4242-4242")] // 数字以外を含む
    [InlineData("")]
    public void 検査数字が合わないカード番号は弾かれる(string number)
        => Assert.False(CardValidator.IsLuhnValid(number));

    [Theory]
    [InlineData("4242424242424242", "VISA")]
    [InlineData("5555555555554444", "Mastercard")]
    [InlineData("2223003122003222", "Mastercard")]
    [InlineData("378282246310005", "AMEX")]
    [InlineData("3530111333300000", "JCB")]
    [InlineData("30569309025904", "Diners")]
    [InlineData("9999999999999999", "UNKNOWN")]
    public void カードブランドを判定できる(string number, string expected)
        => Assert.Equal(expected, CardValidator.DetectBrand(number));

    [Fact]
    public void 当月末までは有効期限内として扱う()
    {
        var now = new DateTime(2026, 9, 10, 12, 0, 0);

        Assert.True(CardValidator.IsExpiryValid(9, 2026, now));    // 当月
        Assert.True(CardValidator.IsExpiryValid(10, 2026, now));   // 翌月
        Assert.False(CardValidator.IsExpiryValid(8, 2026, now));   // 前月
        Assert.False(CardValidator.IsExpiryValid(12, 2025, now));  // 前年
    }

    [Theory]
    [InlineData(13, 2030)]
    [InlineData(0, 2030)]
    [InlineData(6, 1999)]
    public void 月や年が範囲外なら弾かれる(int month, int year)
        => Assert.False(CardValidator.IsExpiryValid(month, year, new DateTime(2026, 9, 10)));

    [Theory]
    [InlineData("VISA", "123", true)]
    [InlineData("VISA", "12", false)]
    [InlineData("VISA", "1234", false)]
    [InlineData("AMEX", "1234", true)]
    [InlineData("AMEX", "123", false)]
    [InlineData("VISA", "12a", false)]
    public void セキュリティコードの桁数をブランドごとに確認する(string brand, string code, bool expected)
        => Assert.Equal(expected, CardValidator.IsSecurityCodeValid(brand, code));
}

/// <summary>決済通知の署名の確認。</summary>
public class WebhookSignatureTests
{
    private const string Secret = "whsec_test_secret";
    private const string Payload = """{"id":"evt_1","type":"payment.captured"}""";

    [Fact]
    public void 同じ本文とシークレットからは同じ署名が得られる()
    {
        var a = WebhookSignature.Compute(Payload, Secret);
        var b = WebhookSignature.Compute(Payload, Secret);

        Assert.Equal(a, b);
        Assert.Equal(64, a.Length);            // HMAC-SHA256 を 16 進で表すと 64 文字
        Assert.True(a.All(c => char.IsAsciiDigit(c) || (c is >= 'a' and <= 'f')));
    }

    [Fact]
    public void 正しい署名は検証を通る()
        => Assert.True(WebhookSignature.Verify(Payload, WebhookSignature.Compute(Payload, Secret), Secret));

    [Fact]
    public void 本文が書き換えられていると検証に失敗する()
    {
        var signature = WebhookSignature.Compute(Payload, Secret);
        var tampered = """{"id":"evt_1","type":"payment.failed"}""";

        Assert.False(WebhookSignature.Verify(tampered, signature, Secret));
    }

    [Fact]
    public void シークレットが違うと検証に失敗する()
    {
        var signature = WebhookSignature.Compute(Payload, "whsec_other");
        Assert.False(WebhookSignature.Verify(Payload, signature, Secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("deadbeef")]
    public void 署名が無いか形式が違う場合は検証に失敗する(string? signature)
        => Assert.False(WebhookSignature.Verify(Payload, signature, Secret));
}
