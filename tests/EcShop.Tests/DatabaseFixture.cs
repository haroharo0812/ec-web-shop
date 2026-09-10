using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using EcShop.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EcShop.Tests;

/// <summary>
/// SQL Server 上に検証用のデータベースを 1 つ作り、テストクラス全体で共有する。
/// 本番用の EcShopDb とは別名（EcShopDb_Test）なので、アプリのデータには影響しない。
/// </summary>
public class DatabaseFixture : IDisposable
{
    /// <summary>テスト用データベースの接続文字列。</summary>
    public const string ConnectionString =
        @"Server=(localdb)\EcShop;Database=EcShopDb_Test;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

    /// <summary>接続できたか。ローカルに SQL Server が無い環境ではテストをスキップする。</summary>
    public bool IsAvailable { get; }

    /// <summary>接続できなかった場合の理由。</summary>
    public string? SkipReason { get; }

    /// <summary>テストで使うカテゴリの ID。</summary>
    public int CategoryId { get; }

    /// <summary>通常配送（送料 660 円・税込 10,000 円以上で無料）の ID。</summary>
    public int ShippingNormalId { get; }

    /// <summary>お急ぎ便（送料 1,100 円・無料条件なし）の ID。</summary>
    public int ShippingExpressId { get; }

    /// <summary>銀行振込（手数料なし・決済代行会社を経由しない）の ID。既定の支払方法として使う。</summary>
    public int PaymentBankId { get; }

    /// <summary>クレジットカード（オンライン決済・手数料なし）の ID。</summary>
    public int PaymentCardId { get; }

    /// <summary>代金引換（手数料 330 円）の ID。</summary>
    public int PaymentCodId { get; }

    /// <summary>コンビニ払い（オンライン決済・手数料 220 円）の ID。</summary>
    public int PaymentCvsId { get; }

    /// <summary>決済連携の設定。</summary>
    public PaymentOptions PaymentOptions { get; } = new();

    /// <summary>テスト用データベースを作り直す。</summary>
    public DatabaseFixture()
    {
        try
        {
            using var db = CreateContext();
            db.Database.EnsureDeleted();
            db.Database.Migrate();

            var category = new Category { Code = "TEST", Name = "テストカテゴリ", SortOrder = 1 };
            var normal = new ShippingMethod
            {
                Code = "NORMAL", Name = "通常配送", Fee = 660m, FreeShippingThreshold = 10000m, SortOrder = 1,
            };
            var express = new ShippingMethod
            {
                Code = "EXPRESS", Name = "お急ぎ便", Fee = 1100m, FreeShippingThreshold = 0m, SortOrder = 2,
            };
            var bank = new PaymentMethod
            {
                Code = "BANK", Name = "銀行振込", Fee = 0m, SortOrder = 1, Type = PaymentType.BankTransfer,
            };
            var card = new PaymentMethod
            {
                Code = "CARD", Name = "クレジットカード", Fee = 0m, SortOrder = 2,
                Type = PaymentType.CardOnline, ProviderCode = SandboxPaymentProcessor.Provider,
            };
            var cod = new PaymentMethod
            {
                Code = "COD", Name = "代金引換", Fee = 330m, SortOrder = 3, Type = PaymentType.CashOnDelivery,
            };
            var cvs = new PaymentMethod
            {
                Code = "CVS", Name = "コンビニ払い", Fee = 220m, SortOrder = 4,
                Type = PaymentType.ConvenienceStore, ProviderCode = SandboxPaymentProcessor.Provider,
            };

            db.Categories.Add(category);
            db.ShippingMethods.AddRange(normal, express);
            db.PaymentMethods.AddRange(bank, card, cod, cvs);
            // マイグレーションで追加済みの設定と重複しないよう、無いものだけ足す。
            UpsertSetting(db, "PointEarnRate", "0.01");
            UpsertSetting(db, "SignupBonusPoints", "0");
            UpsertSetting(db, PaymentService.KeyCaptureMode, "OnShipment");
            db.SaveChanges();

            CategoryId = category.Id;
            ShippingNormalId = normal.Id;
            ShippingExpressId = express.Id;
            PaymentBankId = bank.Id;
            PaymentCardId = card.Id;
            PaymentCodId = cod.Id;
            PaymentCvsId = cvs.Id;

            IsAvailable = true;
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            SkipReason = $"SQL Server (localdb)\\EcShop に接続できませんでした：{ex.Message}";
        }
    }

    /// <summary>設定値を追加または更新する。</summary>
    private static void UpsertSetting(EcShopDbContext db, string key, string value)
    {
        var existing = db.AppSettings.FirstOrDefault(s => s.Key == key);
        if (existing is null) db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else existing.Value = value;
    }

    /// <summary>新しい DbContext を作る。</summary>
    public EcShopDbContext CreateContext()
    {
        // アプリ本体と同じプロバイダ設定を使い、設定違いによる不具合の見落としを防ぐ。
        var options = new DbContextOptionsBuilder<EcShopDbContext>()
            .UseSqlServer(ConnectionString, EcShopDbOptions.Configure)
            .Options;
        return new EcShopDbContext(options);
    }

    /// <summary>売上確定のタイミング設定を変更する。</summary>
    public void SetCaptureMode(PaymentCaptureMode mode)
    {
        using var db = CreateContext();
        var setting = db.AppSettings.First(s => s.Key == PaymentService.KeyCaptureMode);
        setting.Value = mode.ToString();
        db.SaveChanges();
    }

    /// <summary>テスト用の商品を追加して ID を返す。</summary>
    public int AddProduct(string code, decimal unitPrice, int stock, decimal taxRate = 0.10m, int maxOrderQty = 10)
    {
        using var db = CreateContext();
        var product = new Product
        {
            Code = code,
            Name = $"テスト商品 {code}",
            CategoryId = CategoryId,
            UnitPrice = unitPrice,
            TaxRate = taxRate,
            StockQty = stock,
            MaxOrderQty = maxOrderQty,
            IsPublished = true,
        };
        db.Products.Add(product);
        db.SaveChanges();
        return product.Id;
    }

    /// <summary>テスト用の会員を追加して ID を返す。</summary>
    public int AddCustomer(string email, int points = 0)
    {
        using var db = CreateContext();
        var customer = new Customer
        {
            Email = email,
            PasswordHash = PasswordHasher.Hash("Passw0rd!"),
            Name = "テスト太郎",
            PostalCode = "1000005",
            Prefecture = "東京都",
            City = "千代田区",
            Address1 = "丸の内1-1-1",
            PointBalance = points,
        };
        db.Customers.Add(customer);
        db.SaveChanges();
        return customer.Id;
    }

    /// <summary>
    /// 既存のテストが使うサービス一式。決済まで含めて確認する場合は <see cref="CreateAll"/> を使う。
    /// </summary>
    public (EcShopDbContext Db, CartService Carts, CheckoutService Checkout, AccountService Accounts, AdminService Admin) CreateServices()
    {
        var all = CreateAll();
        return (all.Db, all.Carts, all.Checkout, all.Accounts, all.Admin);
    }

    /// <summary>決済を含むサービス一式を組み立てる。</summary>
    public TestServices CreateAll()
    {
        var db = CreateContext();
        var settings = new SettingsService(db);
        var carts = new CartService(db);

        var processor = new SandboxPaymentProcessor(new TestDbContextFactory());
        var registry = new PaymentGatewayRegistry([new SandboxPaymentGateway(processor)]);
        var payments = new PaymentService(db, registry, PaymentOptions, settings, NullLogger<PaymentService>.Instance);

        var checkout = new CheckoutService(db, carts, settings, payments);
        var accounts = new AccountService(db, settings);
        var admin = new AdminService(db, payments);

        return new TestServices(db, carts, checkout, accounts, admin, payments, processor);
    }

    /// <inheritdoc />
    public void Dispose() => GC.SuppressFinalize(this);

    /// <summary>テストから使うサービス一式。</summary>
    /// <param name="Db">データベースコンテキスト。</param>
    /// <param name="Carts">かご。</param>
    /// <param name="Checkout">注文。</param>
    /// <param name="Accounts">会員。</param>
    /// <param name="Admin">管理。</param>
    /// <param name="Payments">決済。</param>
    /// <param name="Sandbox">疑似決済会社。</param>
    public sealed record TestServices(
        EcShopDbContext Db,
        CartService Carts,
        CheckoutService Checkout,
        AccountService Accounts,
        AdminService Admin,
        PaymentService Payments,
        SandboxPaymentProcessor Sandbox) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => Db.Dispose();
    }

    /// <summary>
    /// 疑似決済会社が自分の台帳を読み書きするための DbContext ファクトリ。
    /// 加盟店側とは別の接続を使うことで、外部システムとの境界をテストでも再現する。
    /// </summary>
    private sealed class TestDbContextFactory : IDbContextFactory<EcShopDbContext>
    {
        public EcShopDbContext CreateDbContext() => new(
            new DbContextOptionsBuilder<EcShopDbContext>()
                .UseSqlServer(ConnectionString, EcShopDbOptions.Configure)
                .Options);
    }
}

/// <summary>
/// データベースを使うテストをひとつのコレクションにまとめる。
/// テスト用データベースは 1 つしかないため、クラスをまたいで並行実行させない。
/// </summary>
[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    /// <summary>コレクション名。</summary>
    public const string Name = "Database";
}
