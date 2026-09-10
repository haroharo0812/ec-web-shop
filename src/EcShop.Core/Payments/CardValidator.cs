namespace EcShop.Core.Payments;

/// <summary>カード番号の形式検査とブランド判定。決済代行会社が行う検査を模したもの。</summary>
public static class CardValidator
{
    /// <summary>Luhn アルゴリズムでカード番号の検査数字を確認する。</summary>
    public static bool IsLuhnValid(string digits)
    {
        if (digits.Length < 12 || digits.Length > 19 || !digits.All(char.IsDigit)) return false;

        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var n = digits[i] - '0';
            if (alternate)
            {
                n *= 2;
                if (n > 9) n -= 9;
            }
            sum += n;
            alternate = !alternate;
        }
        return sum % 10 == 0;
    }

    /// <summary>先頭の数字からカードブランドを判定する。</summary>
    public static string DetectBrand(string digits)
    {
        if (digits.Length < 2) return "UNKNOWN";

        if (digits[0] == '4') return "VISA";

        var two = int.Parse(digits[..2]);
        if (two is >= 51 and <= 55) return "Mastercard";
        if (two is 34 or 37) return "AMEX";
        if (two == 35) return "JCB";
        if (two is 36 or 38 or 30) return "Diners";

        if (digits.Length >= 4)
        {
            var four = int.Parse(digits[..4]);
            if (four is >= 2221 and <= 2720) return "Mastercard";
        }
        return "UNKNOWN";
    }

    /// <summary>有効期限が切れていないか確認する。</summary>
    public static bool IsExpiryValid(int month, int year, DateTime now)
    {
        if (month is < 1 or > 12) return false;
        if (year is < 2000 or > 2100) return false;

        // 有効期限はその月の末日まで有効。
        var lastDay = new DateTime(year, month, DateTime.DaysInMonth(year, month), 23, 59, 59);
        return lastDay >= now;
    }

    /// <summary>ブランドに応じたセキュリティコードの桁数を満たすか確認する。</summary>
    public static bool IsSecurityCodeValid(string brand, string code)
    {
        if (string.IsNullOrEmpty(code) || !code.All(char.IsDigit)) return false;
        var required = brand == "AMEX" ? 4 : 3;
        return code.Length == required;
    }
}
