using EcShop.Core.Enums;
using EcShop.Core.Pricing;

namespace EcShop.Tests;

/// <summary>金額計算（税・クーポン・送料・ポイント）の検証。</summary>
public class PricingCalculatorTests
{
    private static PricingInput Input(params PricingLine[] lines) => new() { Lines = lines };

    [Fact]
    public void 明細が空なら全額が０になる()
    {
        var result = PricingCalculator.Calculate(new PricingInput());

        Assert.Equal(0m, result.SubtotalExcludingTax);
        Assert.Equal(0m, result.TaxTotal);
        Assert.Equal(0m, result.GrandTotal);
        Assert.Equal(0, result.TotalQuantity);
    }

    [Fact]
    public void 標準税率のみなら１０パーセントの税額が計算される()
    {
        var result = PricingCalculator.Calculate(Input(new PricingLine(1, 1000m, 0.10m, 3)));

        Assert.Equal(3000m, result.SubtotalExcludingTax);
        Assert.Equal(300m, result.Tax10);
        Assert.Equal(0m, result.Tax8);
        Assert.Equal(3300m, result.GrandTotal);
        Assert.Equal(3, result.TotalQuantity);
    }

    [Fact]
    public void 軽減税率と標準税率が混在すると税額が分けて集計される()
    {
        var result = PricingCalculator.Calculate(Input(
            new PricingLine(1, 1000m, 0.10m, 1),
            new PricingLine(2, 1580m, 0.08m, 2)));

        Assert.Equal(4160m, result.SubtotalExcludingTax);
        Assert.Equal(100m, result.Tax10);
        Assert.Equal(252m, result.Tax8);   // 3160 * 0.08 = 252.8 → 切り捨て
        Assert.Equal(4512m, result.GrandTotal);
    }

    [Fact]
    public void 税額の端数は切り捨てられる()
    {
        // 1 個 105 円 → 105 * 0.08 = 8.4 → 8 円
        var result = PricingCalculator.Calculate(Input(new PricingLine(1, 105m, 0.08m, 1)));

        Assert.Equal(8m, result.Tax8);
        Assert.Equal(113m, result.GrandTotal);
    }

    [Fact]
    public void 定額クーポンは商品計から差し引かれる()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 5000m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 500m, 3000m, 0m),
        });

        Assert.Equal(500m, result.CouponDiscount);
        Assert.Equal(450m, result.Tax10);            // (5000 - 500) * 10%
        Assert.Equal(4950m, result.GrandTotal);
    }

    [Fact]
    public void 最低注文金額に満たないクーポンは適用されない()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 2000m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 500m, 3000m, 0m),
        });

        Assert.Equal(0m, result.CouponDiscount);
        Assert.Equal(2200m, result.GrandTotal);
    }

    [Fact]
    public void 定率クーポンは上限額で頭打ちになる()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 50000m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.Percentage, 10m, 10000m, 3000m),
        });

        Assert.Equal(3000m, result.CouponDiscount);  // 5000 円分だが上限 3000 円
        Assert.Equal(4700m, result.Tax10);
        Assert.Equal(51700m, result.GrandTotal);
    }

    [Fact]
    public void 割引額が商品計を超えることはない()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 800m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 5000m, 0m, 0m),
        });

        Assert.Equal(800m, result.CouponDiscount);
        Assert.Equal(0m, result.Tax10);
        Assert.Equal(0m, result.GrandTotal);
    }

    [Fact]
    public void クーポン割引は税率ごとに按分される()
    {
        // 税抜合計 10,000（10% 対象 6,000／8% 対象 4,000）に 1,000 円割引。
        // 按分は 600 / 400。税額は (6000-600)*10% = 540、(4000-400)*8% = 288。
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines =
            [
                new PricingLine(1, 6000m, 0.10m, 1),
                new PricingLine(2, 4000m, 0.08m, 1),
            ],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 1000m, 0m, 0m),
        });

        Assert.Equal(1000m, result.CouponDiscount);
        Assert.Equal(540m, result.Tax10);
        Assert.Equal(288m, result.Tax8);
    }

    [Fact]
    public void 按分の端数は合計が一致するように調整される()
    {
        var allocated = PricingCalculator.AllocateProRata(1000m, [333m, 333m, 334m]);

        Assert.Equal(1000m, allocated.Sum());
        Assert.All(allocated, a => Assert.True(a >= 0));
    }

    [Fact]
    public void 送料は無料条件を満たすと０円になる()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 10000m, 0.10m, 1)],   // 税込 11,000
            Shipping = new ShippingTerms(660m, 10000m),
        });

        Assert.Equal(0m, result.ShippingFee);
        Assert.True(result.IsFreeShippingApplied);
        Assert.Equal(11000m, result.GrandTotal);
    }

    [Fact]
    public void 送料無料の条件に満たない場合は不足額が案内される()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 5000m, 0.10m, 1)],    // 税込 5,500
            Shipping = new ShippingTerms(660m, 10000m),
        });

        Assert.Equal(660m, result.ShippingFee);
        Assert.False(result.IsFreeShippingApplied);
        Assert.Equal(4500m, result.AmountToFreeShipping);
        Assert.Equal(6160m, result.GrandTotal);
    }

    [Fact]
    public void 割引後の金額で送料無料を判定する()
    {
        // 税込 11,000 だが 2,000 円割引で 8,800 になるため送料は無料にならない。
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 10000m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 2000m, 0m, 0m),
            Shipping = new ShippingTerms(660m, 10000m),
        });

        Assert.Equal(8800m, result.GoodsTotalIncludingTax);
        Assert.Equal(660m, result.ShippingFee);
    }

    [Fact]
    public void 決済手数料は請求額に加算される()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 1000m, 0.10m, 1)],
            Shipping = new ShippingTerms(660m, 0m),
            PaymentFee = 330m,
        });

        Assert.Equal(2090m, result.GrandTotal);   // 1000 + 100 + 660 + 330
    }

    [Fact]
    public void 利用ポイントは保有残高を超えない()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 10000m, 0.10m, 1)],
            RequestedPoints = 5000,
            AvailablePoints = 1200,
        });

        Assert.Equal(1200, result.PointsUsed);
        Assert.Equal(9800m, result.GrandTotal);
    }

    [Fact]
    public void 利用ポイントは請求額を超えない()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 1000m, 0.10m, 1)],   // 税込 1,100
            RequestedPoints = 5000,
            AvailablePoints = 5000,
        });

        Assert.Equal(1100, result.PointsUsed);
        Assert.Equal(0m, result.GrandTotal);
    }

    [Fact]
    public void 負のポイント指定は０として扱う()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 1000m, 0.10m, 1)],
            RequestedPoints = -500,
            AvailablePoints = 1000,
        });

        Assert.Equal(0, result.PointsUsed);
        Assert.Equal(1100m, result.GrandTotal);
    }

    [Fact]
    public void ポイントは割引後の税抜商品金額に対して付与される()
    {
        var result = PricingCalculator.Calculate(new PricingInput
        {
            Lines = [new PricingLine(1, 10000m, 0.10m, 1)],
            Coupon = new CouponTerms(DiscountType.FixedAmount, 1000m, 0m, 0m),
            Shipping = new ShippingTerms(660m, 0m),
            PaymentFee = 330m,
            PointEarnRate = 0.01m,
        });

        // (10000 - 1000) * 1% = 90。送料・手数料は対象外。
        Assert.Equal(90, result.PointsEarned);
    }

    [Fact]
    public void 数量が０以下の明細は無視される()
    {
        var result = PricingCalculator.Calculate(Input(
            new PricingLine(1, 1000m, 0.10m, 2),
            new PricingLine(2, 9999m, 0.10m, 0)));

        Assert.Equal(2000m, result.SubtotalExcludingTax);
        Assert.Equal(2, result.TotalQuantity);
    }

    [Fact]
    public void クーポンなしのときは割引が０になる()
    {
        var discount = PricingCalculator.CalculateCouponDiscount(null, 10000m);
        Assert.Equal(0m, discount);
    }
}
