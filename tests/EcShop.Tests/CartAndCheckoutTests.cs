using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Tests;

/// <summary>
/// SQL Server を実際に使って、かご・注文確定・在庫引き当て・キャンセルまでを検証する。
/// </summary>
[Collection(DatabaseCollection.Name)]
public class CartAndCheckoutTests(DatabaseFixture fixture)
{
    /// <summary>SQL Server に接続できることを確認する。接続できない場合はテストを失敗させる。</summary>
    private void RequireDatabase() => Assert.True(fixture.IsAvailable, fixture.SkipReason ?? "");

    [Fact]
    public async Task かごに商品を入れると点数が数えられる()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("CART-001", 1000m, 10);
        var owner = new CartOwner(null, "guest-" + Guid.NewGuid().ToString("N"));

        var (db, carts, _, _, _) = fixture.CreateServices();
        using (db)
        {
            Assert.True((await carts.AddAsync(owner, productId, 2)).Succeeded);
            Assert.Equal(2, await carts.GetItemCountAsync(owner));

            // 同じ商品をもう一度入れると数量が合算される。
            Assert.True((await carts.AddAsync(owner, productId, 1)).Succeeded);
            Assert.Equal(3, await carts.GetItemCountAsync(owner));
        }
    }

    [Fact]
    public async Task 在庫を超える数量はかごに入れられない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("CART-002", 1000m, 2);
        var owner = new CartOwner(null, "guest-" + Guid.NewGuid().ToString("N"));

        var (db, carts, _, _, _) = fixture.CreateServices();
        using (db)
        {
            var result = await carts.AddAsync(owner, productId, 3);

            Assert.False(result.Succeeded);
            Assert.Contains("在庫", result.Error!);
            Assert.Equal(0, await carts.GetItemCountAsync(owner));
        }
    }

    [Fact]
    public async Task 注文上限を超える数量はかごに入れられない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("CART-003", 1000m, 50, maxOrderQty: 3);
        var owner = new CartOwner(null, "guest-" + Guid.NewGuid().ToString("N"));

        var (db, carts, _, _, _) = fixture.CreateServices();
        using (db)
        {
            var result = await carts.AddAsync(owner, productId, 4);

            Assert.False(result.Succeeded);
            Assert.Contains("までです", result.Error!);
        }
    }

    [Fact]
    public async Task 未ログインのかごはログイン時に会員のかごへ引き継がれる()
    {
        RequireDatabase();
        var productA = fixture.AddProduct("MERGE-A", 1000m, 10);
        var productB = fixture.AddProduct("MERGE-B", 2000m, 10);
        var customerId = fixture.AddCustomer($"merge{Guid.NewGuid():N}@example.com");

        var guestKey = "guest-" + Guid.NewGuid().ToString("N");
        var guest = new CartOwner(null, guestKey);
        var member = new CartOwner(customerId, null);

        var (db, carts, _, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(member, productA, 1);
            await carts.AddAsync(guest, productA, 2);
            await carts.AddAsync(guest, productB, 1);

            await carts.MergeGuestCartAsync(guestKey, customerId);

            var merged = await carts.GetCartWithItemsAsync(member);
            Assert.Equal(2, merged.Items.Count);
            Assert.Equal(3, merged.Items.First(i => i.ProductId == productA).Quantity);
            Assert.Equal(1, merged.Items.First(i => i.ProductId == productB).Quantity);

            // 未ログイン側のかごは削除されている。
            Assert.Equal(0, await carts.GetItemCountAsync(guest));
        }
    }

    [Fact]
    public async Task 注文を確定すると在庫が減りポイントが付与される()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ORDER-001", 5000m, 10);
        var customerId = fixture.AddCustomer($"order{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 2);

            var result = await checkout.PlaceOrderAsync(BuildRequest(customerId));

            Assert.True(result.Succeeded, result.Error);
            var order = result.Value!;

            Assert.Equal(OrderStatus.Pending, order.Status);
            Assert.Matches(@"^\d{8}-\d{4}$", order.OrderNo);
            Assert.Equal(10000m, order.SubtotalExcludingTax);
            Assert.Equal(1000m, order.Tax10);
            Assert.Equal(0m, order.ShippingFee);         // 税込 11,000 で送料無料
            Assert.Equal(11000m, order.GrandTotal);
            Assert.Equal(100, order.PointsEarned);

            // 在庫が引き当てられている。
            Assert.Equal(8, await db.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());

            // ポイントが加算されている。
            Assert.Equal(100, await db.Customers.Where(c => c.Id == customerId).Select(c => c.PointBalance).FirstAsync());

            // 在庫履歴が残っている。
            Assert.True(await db.StockTransactions.AnyAsync(s => s.OrderId == order.Id && s.Quantity == -2));

            // かごは空になっている。
            Assert.Equal(0, await carts.GetItemCountAsync(owner));
        }
    }

    [Fact]
    public async Task 送料と代引き手数料が請求額に反映される()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ORDER-002", 3000m, 10);
        var customerId = fixture.AddCustomer($"fee{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 1);

            // 代金引換（手数料 330 円）を選ぶ。
            var result = await checkout.PlaceOrderAsync(
                BuildRequest(customerId) with { PaymentMethodId = fixture.PaymentCodId });

            Assert.True(result.Succeeded, result.Error);
            var order = result.Value!;

            Assert.Equal(660m, order.ShippingFee);
            Assert.Equal(330m, order.PaymentFee);
            Assert.Equal(4290m, order.GrandTotal);   // 3000 + 300 + 660 + 330
        }
    }

    [Fact]
    public async Task ポイントを利用すると残高が減り請求額が下がる()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ORDER-003", 5000m, 10);
        var customerId = fixture.AddCustomer($"point{Guid.NewGuid():N}@example.com", points: 1000);
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 2);

            var result = await checkout.PlaceOrderAsync(BuildRequest(customerId) with { PointsUsed = 1000 });

            Assert.True(result.Succeeded, result.Error);
            var order = result.Value!;

            Assert.Equal(1000, order.PointsUsed);
            Assert.Equal(10000m, order.GrandTotal);   // 11,000 − 1,000

            // 1,000 使って 100 付与されるので残高は 100。
            Assert.Equal(100, await db.Customers.Where(c => c.Id == customerId).Select(c => c.PointBalance).FirstAsync());
            Assert.Equal(2, await db.PointTransactions.CountAsync(p => p.OrderId == order.Id));
        }
    }

    [Fact]
    public async Task クーポンを使うと割引され利用実績が記録される()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ORDER-004", 5000m, 10);
        var customerId = fixture.AddCustomer($"coupon{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);
        var code = "TEST" + Random.Shared.Next(10000, 99999);

        using (var seed = fixture.CreateContext())
        {
            seed.Coupons.Add(new Coupon
            {
                Code = code,
                Name = "テスト割引",
                DiscountType = DiscountType.FixedAmount,
                DiscountValue = 500m,
                MinOrderAmount = 1000m,
                ValidFrom = DateTime.Today.AddDays(-1),
                ValidTo = DateTime.Today.AddDays(30),
                PerCustomerLimit = 1,
            });
            seed.SaveChanges();
        }

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 1);

            var result = await checkout.PlaceOrderAsync(BuildRequest(customerId) with { CouponCode = code });

            Assert.True(result.Succeeded, result.Error);
            var order = result.Value!;

            Assert.Equal(500m, order.CouponDiscount);
            Assert.Equal(450m, order.Tax10);              // (5000 − 500) × 10%
            Assert.Equal(5610m, order.GrandTotal);        // 4500 + 450 + 660（送料）

            Assert.Equal(1, await db.Coupons.Where(c => c.Code == code).Select(c => c.UsedCount).FirstAsync());
            Assert.True(await db.CouponRedemptions.AnyAsync(r => r.OrderId == order.Id));

            // 同じ会員は 2 回目を使えない。
            var second = await checkout.ValidateCouponAsync(code, customerId, 5000m);
            Assert.False(second.Succeeded);
            Assert.Contains("利用済み", second.Error!);
        }
    }

    [Fact]
    public async Task 期限切れのクーポンは使えない()
    {
        RequireDatabase();
        var code = "EXPIRED" + Random.Shared.Next(10000, 99999);
        using (var seed = fixture.CreateContext())
        {
            seed.Coupons.Add(new Coupon
            {
                Code = code,
                Name = "期限切れ",
                DiscountType = DiscountType.FixedAmount,
                DiscountValue = 500m,
                ValidFrom = DateTime.Today.AddDays(-30),
                ValidTo = DateTime.Today.AddDays(-1),
            });
            seed.SaveChanges();
        }

        var (db, _, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            var result = await checkout.ValidateCouponAsync(code, null, 10000m);

            Assert.False(result.Succeeded);
            Assert.Contains("有効期限", result.Error!);
        }
    }

    [Fact]
    public async Task 在庫を超える注文は確定できずかごも残る()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ORDER-005", 1000m, 2);
        var customerId = fixture.AddCustomer($"stock{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 2);

            // かごに入れたあとで在庫が減ったことを想定して直接更新する。
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE Products SET StockQty = 1 WHERE Id = {productId}");

            var result = await checkout.PlaceOrderAsync(BuildRequest(customerId));

            Assert.False(result.Succeeded);
            Assert.Contains("在庫", result.Error!);

            // 注文は作られず、かごの中身も残っている。
            Assert.False(await db.Orders.AnyAsync(o => o.CustomerId == customerId));
            Assert.Equal(2, await carts.GetItemCountAsync(owner));
            Assert.Equal(1, await db.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
        }
    }

    [Fact]
    public async Task 空のかごでは注文できない()
    {
        RequireDatabase();
        var customerId = fixture.AddCustomer($"empty{Guid.NewGuid():N}@example.com");

        var (db, _, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            var result = await checkout.PlaceOrderAsync(BuildRequest(customerId));

            Assert.False(result.Succeeded);
            Assert.Contains("かご", result.Error!);
        }
    }

    [Fact]
    public async Task 注文をキャンセルすると在庫とポイントが元に戻る()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("CANCEL-001", 5000m, 10);
        var customerId = fixture.AddCustomer($"cancel{Guid.NewGuid():N}@example.com", points: 1000);
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 2);
            var placed = await checkout.PlaceOrderAsync(BuildRequest(customerId) with { PointsUsed = 1000 });
            Assert.True(placed.Succeeded, placed.Error);
            var orderId = placed.Value!.Id;

            var cancelled = await checkout.CancelByCustomerAsync(orderId, customerId, "テストによるキャンセル");
            Assert.True(cancelled.Succeeded, cancelled.Error);

            using var verify = fixture.CreateContext();
            var order = await verify.Orders.FirstAsync(o => o.Id == orderId);
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.NotNull(order.CancelledAt);

            // 在庫が戻っている。
            Assert.Equal(10, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());

            // ポイントは元の 1,000 に戻る（付与 100 の取り消し＋利用 1,000 の返還）。
            Assert.Equal(1000, await verify.Customers.Where(c => c.Id == customerId).Select(c => c.PointBalance).FirstAsync());
        }
    }

    [Fact]
    public async Task 出荷済みの注文は会員がキャンセルできない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("CANCEL-002", 1000m, 10);
        var customerId = fixture.AddCustomer($"shipped{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);

        int orderId;
        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 1);
            var placed = await checkout.PlaceOrderAsync(BuildRequest(customerId));
            orderId = placed.Value!.Id;

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE Orders SET Status = {(int)OrderStatus.Shipped} WHERE Id = {orderId}");
        }

        // 出荷後のキャンセル要求は、別リクエスト（別の DbContext）として実行する。
        var (db2, _, checkout2, _, _) = fixture.CreateServices();
        using (db2)
        {
            var result = await checkout2.CancelByCustomerAsync(orderId, customerId, "テスト");

            Assert.False(result.Succeeded);
            Assert.Contains("出荷", result.Error!);
        }
    }

    [Fact]
    public async Task 他人の注文は参照もキャンセルもできない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("SECURE-001", 1000m, 10);
        var ownerId = fixture.AddCustomer($"owner{Guid.NewGuid():N}@example.com");
        var otherId = fixture.AddCustomer($"other{Guid.NewGuid():N}@example.com");

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(new CartOwner(ownerId, null), productId, 1);
            var placed = await checkout.PlaceOrderAsync(BuildRequest(ownerId));
            var orderId = placed.Value!.Id;

            Assert.Null(await checkout.GetOrderAsync(orderId, otherId));

            var result = await checkout.CancelByCustomerAsync(orderId, otherId, "不正なキャンセル");
            Assert.False(result.Succeeded);
        }
    }

    [Fact]
    public async Task 管理者が出荷まで進めるとステータス履歴が残る()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ADMIN-001", 2000m, 10);
        var customerId = fixture.AddCustomer($"admin{Guid.NewGuid():N}@example.com");

        var (db, carts, checkout, _, admin) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(new CartOwner(customerId, null), productId, 1);
            var placed = await checkout.PlaceOrderAsync(BuildRequest(customerId));
            var orderId = placed.Value!.Id;

            Assert.True((await admin.ChangeOrderStatusAsync(orderId, OrderStatus.Paid, "admin", null, null, checkout)).Succeeded);
            Assert.True((await admin.ChangeOrderStatusAsync(orderId, OrderStatus.Preparing, "admin", null, null, checkout)).Succeeded);
            Assert.True((await admin.ChangeOrderStatusAsync(orderId, OrderStatus.Shipped, "admin", null, "TRK123456", checkout)).Succeeded);

            // 出荷済みからキャンセルへは進めない。
            var invalid = await admin.ChangeOrderStatusAsync(orderId, OrderStatus.Cancelled, "admin", null, null, checkout);
            Assert.False(invalid.Succeeded);

            using var verify = fixture.CreateContext();
            var order = await verify.Orders.Include(o => o.Histories).FirstAsync(o => o.Id == orderId);
            Assert.Equal(OrderStatus.Shipped, order.Status);
            Assert.Equal("TRK123456", order.TrackingNo);
            Assert.NotNull(order.PaidAt);
            Assert.NotNull(order.ShippedAt);
            Assert.Equal(4, order.Histories.Count);   // 受付＋3 回の遷移
        }
    }

    [Fact]
    public async Task 管理者のキャンセルでも在庫が戻る()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("ADMIN-002", 2000m, 5);
        var customerId = fixture.AddCustomer($"admincancel{Guid.NewGuid():N}@example.com");

        var (db, carts, checkout, _, admin) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(new CartOwner(customerId, null), productId, 3);
            var placed = await checkout.PlaceOrderAsync(BuildRequest(customerId));
            var orderId = placed.Value!.Id;

            Assert.Equal(2, await db.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());

            var result = await admin.ChangeOrderStatusAsync(
                orderId, OrderStatus.Cancelled, "admin", "在庫確保できず", null, checkout);
            Assert.True(result.Succeeded, result.Error);

            using var verify = fixture.CreateContext();
            Assert.Equal(5, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
            Assert.Equal(OrderStatus.Cancelled, await verify.Orders.Where(o => o.Id == orderId).Select(o => o.Status).FirstAsync());
        }
    }

    [Fact]
    public async Task 在庫調整で在庫がマイナスにはならない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("STOCK-001", 1000m, 3);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var ng = await admin.AdjustStockAsync(productId, -5, StockTransactionType.Adjust, "過剰な減算", "admin");
            Assert.False(ng.Succeeded);

            var ok = await admin.AdjustStockAsync(productId, 7, StockTransactionType.Receive, "入荷", "admin");
            Assert.True(ok.Succeeded);
            Assert.Equal(10, await db.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
        }
    }

    [Fact]
    public async Task 注文番号は同じ日に連番で採番される()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("SEQ-001", 1000m, 20);
        var customerId = fixture.AddCustomer($"seq{Guid.NewGuid():N}@example.com");
        var owner = new CartOwner(customerId, null);

        var (db, carts, checkout, _, _) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(owner, productId, 1);
            var first = (await checkout.PlaceOrderAsync(BuildRequest(customerId))).Value!;

            await carts.AddAsync(owner, productId, 1);
            var second = (await checkout.PlaceOrderAsync(BuildRequest(customerId))).Value!;

            var prefix = DateTime.Now.ToString("yyyyMMdd") + "-";
            Assert.StartsWith(prefix, first.OrderNo, StringComparison.Ordinal);
            Assert.StartsWith(prefix, second.OrderNo, StringComparison.Ordinal);

            var firstSeq = int.Parse(first.OrderNo[prefix.Length..]);
            var secondSeq = int.Parse(second.OrderNo[prefix.Length..]);
            Assert.Equal(firstSeq + 1, secondSeq);
        }
    }

    private PlaceOrderRequest BuildRequest(int customerId) => new()
    {
        CustomerId = customerId,
        ShippingMethodId = fixture.ShippingNormalId,
        PaymentMethodId = fixture.PaymentBankId,
        ShipToName = "テスト太郎",
        ShipToPhone = "03-1234-5678",
        ShipToPostalCode = "1000005",
        ShipToPrefecture = "東京都",
        ShipToCity = "千代田区",
        ShipToAddress1 = "丸の内1-1-1",
    };
}
