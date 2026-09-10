using EcShop.Core.Enums;

namespace EcShop.Core.Pricing;

/// <summary>金額計算の 1 明細。単価は税抜。</summary>
/// <param name="ProductId">商品 ID。</param>
/// <param name="UnitPriceExcludingTax">税抜単価。</param>
/// <param name="TaxRate">消費税率（0.10 / 0.08）。</param>
/// <param name="Quantity">数量。</param>
public sealed record PricingLine(int ProductId, decimal UnitPriceExcludingTax, decimal TaxRate, int Quantity)
{
    /// <summary>明細金額（税抜）。</summary>
    public decimal LineAmountExcludingTax => UnitPriceExcludingTax * Quantity;
}

/// <summary>クーポンの割引条件だけを取り出した計算用の値。</summary>
/// <param name="DiscountType">割引方式。</param>
/// <param name="DiscountValue">定額なら円、定率なら％。</param>
/// <param name="MinOrderAmount">適用に必要な最低商品金額（税抜）。</param>
/// <param name="MaxDiscountAmount">定率のときの割引上限額。0 は上限なし。</param>
public sealed record CouponTerms(
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal MinOrderAmount,
    decimal MaxDiscountAmount);

/// <summary>配送方法の送料条件。</summary>
/// <param name="Fee">送料（税込）。</param>
/// <param name="FreeShippingThreshold">送料無料になる商品金額（税込）。0 は無料条件なし。</param>
public sealed record ShippingTerms(decimal Fee, decimal FreeShippingThreshold);

/// <summary>金額計算の入力。</summary>
public sealed class PricingInput
{
    /// <summary>明細。</summary>
    public IReadOnlyList<PricingLine> Lines { get; init; } = Array.Empty<PricingLine>();

    /// <summary>適用するクーポン条件。未適用なら null。</summary>
    public CouponTerms? Coupon { get; init; }

    /// <summary>配送方法の条件。null なら送料 0 円。</summary>
    public ShippingTerms? Shipping { get; init; }

    /// <summary>決済手数料（税込）。</summary>
    public decimal PaymentFee { get; init; }

    /// <summary>利用したいポイント。保有残高・請求額を超える分は自動的に切り詰める。</summary>
    public int RequestedPoints { get; init; }

    /// <summary>会員のポイント残高。</summary>
    public int AvailablePoints { get; init; }

    /// <summary>ポイント付与率（0.01 なら 1％）。</summary>
    public decimal PointEarnRate { get; init; } = 0.01m;
}

/// <summary>金額計算の結果。画面表示と注文伝票の双方で使う。</summary>
public sealed class PricingResult
{
    /// <summary>商品計（税抜）。</summary>
    public decimal SubtotalExcludingTax { get; init; }

    /// <summary>クーポン割引額（税抜ベース）。</summary>
    public decimal CouponDiscount { get; init; }

    /// <summary>消費税額（8％対象）。</summary>
    public decimal Tax8 { get; init; }

    /// <summary>消費税額（10％対象）。</summary>
    public decimal Tax10 { get; init; }

    /// <summary>消費税の合計。</summary>
    public decimal TaxTotal => Tax8 + Tax10;

    /// <summary>割引後の商品金額（税込）。送料無料の判定にも使う。</summary>
    public decimal GoodsTotalIncludingTax => SubtotalExcludingTax - CouponDiscount + TaxTotal;

    /// <summary>適用後の送料。無料条件を満たしたときは 0。</summary>
    public decimal ShippingFee { get; init; }

    /// <summary>送料無料が適用されたか。</summary>
    public bool IsFreeShippingApplied { get; init; }

    /// <summary>決済手数料。</summary>
    public decimal PaymentFee { get; init; }

    /// <summary>ポイント利用前の請求額。</summary>
    public decimal TotalBeforePoints => GoodsTotalIncludingTax + ShippingFee + PaymentFee;

    /// <summary>実際に利用するポイント。</summary>
    public int PointsUsed { get; init; }

    /// <summary>請求金額。</summary>
    public decimal GrandTotal => TotalBeforePoints - PointsUsed;

    /// <summary>今回付与されるポイント。</summary>
    public int PointsEarned { get; init; }

    /// <summary>合計数量。</summary>
    public int TotalQuantity { get; init; }

    /// <summary>送料無料まであといくら必要か。既に無料、または無料条件がない場合は 0。</summary>
    public decimal AmountToFreeShipping { get; init; }
}

/// <summary>
/// 注文金額の計算。カート画面・注文確認画面・注文確定処理のすべてがこのクラスを通ることで、
/// 表示額と請求額が食い違わないようにしている。
/// </summary>
public static class PricingCalculator
{
    /// <summary>8％（軽減税率）の判定に使う税率。</summary>
    public const decimal ReducedTaxRate = 0.08m;

    /// <summary>標準税率。</summary>
    public const decimal StandardTaxRate = 0.10m;

    /// <summary>入力から請求額一式を求める。</summary>
    public static PricingResult Calculate(PricingInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var lines = input.Lines.Where(l => l.Quantity > 0).ToList();
        var subtotalExcl = lines.Sum(l => l.LineAmountExcludingTax);
        var totalQty = lines.Sum(l => l.Quantity);

        var discount = CalculateCouponDiscount(input.Coupon, subtotalExcl);

        // 税率ごとに束ねて、割引を按分してから税額を求める。
        var groups = lines
            .GroupBy(l => l.TaxRate)
            .Select(g => new { Rate = g.Key, Base = g.Sum(l => l.LineAmountExcludingTax) })
            .OrderBy(g => g.Rate)
            .ToList();

        var allocated = AllocateProRata(discount, groups.Select(g => g.Base).ToList());

        decimal tax8 = 0m, tax10 = 0m;
        for (var i = 0; i < groups.Count; i++)
        {
            var taxable = groups[i].Base - allocated[i];
            if (taxable < 0) taxable = 0;
            var tax = Math.Floor(taxable * groups[i].Rate);
            if (groups[i].Rate <= ReducedTaxRate) tax8 += tax;
            else tax10 += tax;
        }

        var goodsTotalIncl = subtotalExcl - discount + tax8 + tax10;

        var shippingFee = 0m;
        var freeApplied = false;
        var toFree = 0m;
        if (input.Shipping is { } ship)
        {
            if (ship.FreeShippingThreshold > 0 && goodsTotalIncl >= ship.FreeShippingThreshold)
            {
                shippingFee = 0m;
                freeApplied = ship.Fee > 0;
            }
            else
            {
                shippingFee = ship.Fee;
                if (ship.FreeShippingThreshold > 0 && ship.Fee > 0)
                    toFree = ship.FreeShippingThreshold - goodsTotalIncl;
            }
        }

        var totalBeforePoints = goodsTotalIncl + shippingFee + input.PaymentFee;

        var points = Math.Max(0, input.RequestedPoints);
        points = Math.Min(points, Math.Max(0, input.AvailablePoints));
        points = (int)Math.Min(points, Math.Max(0m, totalBeforePoints));

        // 付与は割引後の税抜商品金額に対して行う（送料・手数料は付与対象外）。
        var earnBase = subtotalExcl - discount;
        var earned = earnBase <= 0 ? 0 : (int)Math.Floor(earnBase * input.PointEarnRate);

        return new PricingResult
        {
            SubtotalExcludingTax = subtotalExcl,
            CouponDiscount = discount,
            Tax8 = tax8,
            Tax10 = tax10,
            ShippingFee = shippingFee,
            IsFreeShippingApplied = freeApplied,
            PaymentFee = input.PaymentFee,
            PointsUsed = points,
            PointsEarned = earned,
            TotalQuantity = totalQty,
            AmountToFreeShipping = toFree > 0 ? toFree : 0m,
        };
    }

    /// <summary>クーポンの割引額を求める。条件を満たさないときは 0。</summary>
    public static decimal CalculateCouponDiscount(CouponTerms? coupon, decimal subtotalExcludingTax)
    {
        if (coupon is null) return 0m;
        if (subtotalExcludingTax <= 0) return 0m;
        if (subtotalExcludingTax < coupon.MinOrderAmount) return 0m;

        var discount = coupon.DiscountType switch
        {
            DiscountType.FixedAmount => coupon.DiscountValue,
            DiscountType.Percentage => Math.Floor(subtotalExcludingTax * coupon.DiscountValue / 100m),
            _ => 0m,
        };

        if (coupon.MaxDiscountAmount > 0 && discount > coupon.MaxDiscountAmount)
            discount = coupon.MaxDiscountAmount;

        if (discount > subtotalExcludingTax) discount = subtotalExcludingTax;
        return discount < 0 ? 0m : discount;
    }

    /// <summary>
    /// 合計 <paramref name="amount"/> を <paramref name="bases"/> の比率で按分する。
    /// 端数は最も金額の大きい要素に寄せ、按分後の合計が必ず元の金額と一致するようにしている。
    /// </summary>
    internal static List<decimal> AllocateProRata(decimal amount, IReadOnlyList<decimal> bases)
    {
        var result = new List<decimal>(new decimal[bases.Count]);
        if (amount <= 0 || bases.Count == 0) return result;

        var total = bases.Sum();
        if (total <= 0) return result;

        decimal assigned = 0m;
        for (var i = 0; i < bases.Count; i++)
        {
            var share = Math.Floor(amount * bases[i] / total);
            result[i] = share;
            assigned += share;
        }

        var remainder = amount - assigned;
        if (remainder > 0)
        {
            var largest = 0;
            for (var i = 1; i < bases.Count; i++)
                if (bases[i] > bases[largest]) largest = i;
            result[largest] += remainder;
        }

        return result;
    }
}
