using EcShop.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Data;

/// <summary>SQL Server 上の EC サイト用データベースコンテキスト。</summary>
public class EcShopDbContext(DbContextOptions<EcShopDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();
    public DbSet<Review> Reviews => Set<Review>();

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<PointTransaction> PointTransactions => Set<PointTransaction>();
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();

    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<ShippingMethod> ShippingMethods => Set<ShippingMethod>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistories => Set<OrderStatusHistory>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
    public DbSet<SandboxGatewayRecord> SandboxGatewayRecords => Set<SandboxGatewayRecord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // 金額は decimal(18,2)、税率・割引率は decimal(5,4) / decimal(9,2) で固定する。
        foreach (var property in b.Model.GetEntityTypes()
                     .SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            if (property.Name is "TaxRate")
                property.SetColumnType("decimal(5,4)");
            else
                property.SetColumnType("decimal(18,2)");
        }

        b.Entity<Category>(e =>
        {
            e.ToTable("Categories");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne(x => x.Parent).WithMany(x => x.Children)
                .HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Product>(e =>
        {
            e.ToTable("Products");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.CategoryId, x.IsPublished });
            e.HasIndex(x => x.Name);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Category).WithMany(x => x.Products)
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Products_StockQty", "[StockQty] >= 0"));
        });

        b.Entity<StockTransaction>(e =>
        {
            e.ToTable("StockTransactions");
            e.HasIndex(x => new { x.ProductId, x.CreatedAt });
            e.HasOne(x => x.Product).WithMany(x => x.StockTransactions)
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Review>(e =>
        {
            e.ToTable("Reviews");
            e.HasIndex(x => new { x.ProductId, x.Status });
            e.HasOne(x => x.Product).WithMany(x => x.Reviews)
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Customer).WithMany()
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));
        });

        b.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<CustomerAddress>(e =>
        {
            e.ToTable("CustomerAddresses");
            e.HasIndex(x => x.CustomerId);
            e.HasOne(x => x.Customer).WithMany(x => x.Addresses)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Favorite>(e =>
        {
            e.ToTable("Favorites");
            e.HasIndex(x => new { x.CustomerId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Customer).WithMany(x => x.Favorites)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PointTransaction>(e =>
        {
            e.ToTable("PointTransactions");
            e.HasIndex(x => new { x.CustomerId, x.CreatedAt });
            e.HasOne(x => x.Customer).WithMany(x => x.PointTransactions)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AdminUser>(e =>
        {
            e.ToTable("AdminUsers");
            e.HasIndex(x => x.LoginId).IsUnique();
        });

        b.Entity<Cart>(e =>
        {
            e.ToTable("Carts");
            e.HasIndex(x => x.CustomerId);
            e.HasIndex(x => x.SessionKey);
            e.HasOne(x => x.Customer).WithMany()
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CartItem>(e =>
        {
            e.ToTable("CartItems");
            e.HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Cart).WithMany(x => x.Items)
                .HasForeignKey(x => x.CartId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_CartItems_Quantity", "[Quantity] > 0"));
        });

        b.Entity<ShippingMethod>(e =>
        {
            e.ToTable("ShippingMethods");
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<PaymentMethod>(e =>
        {
            e.ToTable("PaymentMethods");
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<Coupon>(e =>
        {
            e.ToTable("Coupons");
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<CouponRedemption>(e =>
        {
            e.ToTable("CouponRedemptions");
            e.HasIndex(x => new { x.CouponId, x.CustomerId });
            e.HasIndex(x => x.OrderId);
            e.HasOne(x => x.Coupon).WithMany(x => x.Redemptions)
                .HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasIndex(x => x.OrderNo).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.OrderedAt });
            e.HasIndex(x => new { x.Status, x.OrderedAt });
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Customer).WithMany(x => x.Orders)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ShippingMethod).WithMany()
                .HasForeignKey(x => x.ShippingMethodId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PaymentMethod).WithMany()
                .HasForeignKey(x => x.PaymentMethodId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderItem>(e =>
        {
            e.ToTable("OrderItems");
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.ProductId);
            e.HasOne(x => x.Order).WithMany(x => x.Items)
                .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderStatusHistory>(e =>
        {
            e.ToTable("OrderStatusHistories");
            e.HasIndex(x => x.OrderId);
            e.HasOne(x => x.Order).WithMany(x => x.Histories)
                .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Inquiry>(e =>
        {
            e.ToTable("Inquiries");
            e.HasIndex(x => new { x.IsHandled, x.CreatedAt });
        });

        b.Entity<AppSetting>(e => e.ToTable("AppSettings"));

        b.Entity<Payment>(e =>
        {
            e.ToTable("Payments");
            // 注文 1 件につき決済 1 件。
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.ProviderPaymentId);
            e.HasIndex(x => x.ActionToken);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Order).WithOne(o => o.Payment)
                .HasForeignKey<Payment>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] >= 0 AND [CapturedAmount] >= 0 AND [RefundedAmount] >= 0"));
        });

        b.Entity<PaymentTransaction>(e =>
        {
            e.ToTable("PaymentTransactions");
            e.HasIndex(x => new { x.PaymentId, x.CreatedAt });
            e.HasOne(x => x.Payment).WithMany(p => p.Transactions)
                .HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PaymentWebhookEvent>(e =>
        {
            e.ToTable("PaymentWebhookEvents");
            // 同じ通知の二重処理を防ぐため、決済代行会社ごとに通知 ID を一意にする。
            e.HasIndex(x => new { x.ProviderCode, x.EventId }).IsUnique();
            e.HasIndex(x => x.ReceivedAt);
        });

        b.Entity<SandboxGatewayRecord>(e =>
        {
            e.ToTable("SandboxGatewayRecords");
            e.HasIndex(x => x.PaymentId).IsUnique();
            e.HasIndex(x => x.IdempotencyKey);
            e.HasIndex(x => x.ThreeDSecureToken);
        });
    }
}
