using EcShop.Core.Enums;
using EcShop.Core.Services;

namespace EcShop.Tests;

/// <summary>
/// 管理画面の集計クエリが SQL Server 上で実際に動くことを確認する。
/// 集計は LINQ が SQL へ変換できないと実行時に初めて落ちるため、必ず実データで確かめる。
/// </summary>
[Collection(DatabaseCollection.Name)]
public class AdminReportTests(DatabaseFixture fixture)
{
    private void RequireDatabase() => Assert.True(fixture.IsAvailable, fixture.SkipReason ?? "");

    /// <summary>集計対象（入金確認済）の注文を 1 件作る。</summary>
    private async Task<(int ProductId, decimal Amount, int Quantity)> ArrangeSalesAsync(string code, decimal price, int qty)
    {
        var productId = fixture.AddProduct(code, price, 100);
        var customerId = fixture.AddCustomer($"report{Guid.NewGuid():N}@example.com");

        var (db, carts, checkout, _, admin) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(new CartOwner(customerId, null), productId, qty);
            var placed = await checkout.PlaceOrderAsync(new PlaceOrderRequest
            {
                CustomerId = customerId,
                ShippingMethodId = fixture.ShippingNormalId,
                PaymentMethodId = fixture.PaymentBankId,
                ShipToName = "テスト太郎",
                ShipToPostalCode = "1000005",
                ShipToPrefecture = "東京都",
                ShipToCity = "千代田区",
                ShipToAddress1 = "丸の内1-1-1",
            });
            Assert.True(placed.Succeeded, placed.Error);

            // 売上として集計されるのは入金確認済み以降。
            var moved = await admin.ChangeOrderStatusAsync(
                placed.Value!.Id, OrderStatus.Paid, "admin", null, null, checkout);
            Assert.True(moved.Succeeded, moved.Error);
        }

        return (productId, price * qty, qty);
    }

    [Fact]
    public async Task 商品別売上が集計できる()
    {
        RequireDatabase();
        var (productId, amount, qty) = await ArrangeSalesAsync("RPT-001", 4000m, 2);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var rows = await admin.GetProductSalesAsync(DateTime.Today.AddDays(-1), DateTime.Today, 50);

            var target = rows.FirstOrDefault(r => r.ProductId == productId);
            Assert.NotNull(target);
            Assert.Equal(qty, target!.Quantity);
            Assert.Equal(amount, target.Amount);
            Assert.Equal("RPT-001", target.ProductCode);
        }
    }

    [Fact]
    public async Task カテゴリ別売上が集計できる()
    {
        RequireDatabase();
        await ArrangeSalesAsync("RPT-002", 3000m, 1);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var rows = await admin.GetCategorySalesAsync(DateTime.Today.AddDays(-1), DateTime.Today);

            Assert.NotEmpty(rows);
            var target = rows.First(r => r.CategoryName == "テストカテゴリ");
            Assert.True(target.Amount >= 3000m);
            Assert.True(target.Quantity >= 1);
        }
    }

    [Fact]
    public async Task 日別売上が集計できる()
    {
        RequireDatabase();
        await ArrangeSalesAsync("RPT-003", 5000m, 1);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var rows = await admin.GetDailySalesAsync(DateTime.Today.AddDays(-7), DateTime.Today);

            Assert.NotEmpty(rows);
            var today = rows.First(r => r.Date == DateTime.Today);
            Assert.True(today.Amount > 0);
            Assert.True(today.OrderCount > 0);

            // 日付の昇順で返る。
            Assert.Equal(rows.OrderBy(r => r.Date).Select(r => r.Date), rows.Select(r => r.Date));
        }
    }

    [Fact]
    public async Task ダッシュボードのサマリが取得できる()
    {
        RequireDatabase();
        await ArrangeSalesAsync("RPT-004", 2500m, 2);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var dashboard = await admin.GetDashboardAsync();

            Assert.True(dashboard.TodaySales > 0);
            Assert.True(dashboard.TodayOrders > 0);
            Assert.True(dashboard.CustomerCount > 0);
            Assert.NotEmpty(dashboard.RecentOrders);

            // グラフ用に 14 日分が欠けずに並ぶ。
            Assert.Equal(14, dashboard.DailySales.Count);
            Assert.Equal(DateTime.Today, dashboard.DailySales.Last().Date);
        }
    }

    [Fact]
    public async Task 受注CSVが明細単位で出力される()
    {
        RequireDatabase();
        await ArrangeSalesAsync("RPT-005", 1200m, 3);

        var (db, _, _, _, admin) = fixture.CreateServices();
        using (db)
        {
            var csv = await admin.ExportOrdersCsvAsync(DateTime.Today.AddDays(-1), DateTime.Today);

            var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.StartsWith("注文番号,注文日時,ステータス", lines[0], StringComparison.Ordinal);
            Assert.Contains(lines, l => l.Contains("RPT-005", StringComparison.Ordinal) && l.Contains(",3,", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task キャンセルした注文は売上に含まれない()
    {
        RequireDatabase();
        var productId = fixture.AddProduct("RPT-006", 9000m, 10);
        var customerId = fixture.AddCustomer($"rptcancel{Guid.NewGuid():N}@example.com");

        var (db, carts, checkout, _, admin) = fixture.CreateServices();
        using (db)
        {
            await carts.AddAsync(new CartOwner(customerId, null), productId, 1);
            var placed = await checkout.PlaceOrderAsync(new PlaceOrderRequest
            {
                CustomerId = customerId,
                ShippingMethodId = fixture.ShippingNormalId,
                PaymentMethodId = fixture.PaymentBankId,
                ShipToName = "テスト太郎",
                ShipToPostalCode = "1000005",
                ShipToPrefecture = "東京都",
                ShipToCity = "千代田区",
                ShipToAddress1 = "丸の内1-1-1",
            });
            await admin.ChangeOrderStatusAsync(placed.Value!.Id, OrderStatus.Cancelled, "admin", "テスト", null, checkout);

            var rows = await admin.GetProductSalesAsync(DateTime.Today.AddDays(-1), DateTime.Today, 100);
            Assert.DoesNotContain(rows, r => r.ProductId == productId);
        }
    }
}
