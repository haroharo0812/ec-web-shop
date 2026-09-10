using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>管理トップに出すサマリ。</summary>
public sealed class AdminDashboard
{
    /// <summary>本日の売上（キャンセル・返金を除く）。</summary>
    public decimal TodaySales { get; init; }
    /// <summary>本日の受注件数。</summary>
    public int TodayOrders { get; init; }
    /// <summary>当月の売上。</summary>
    public decimal MonthSales { get; init; }
    /// <summary>当月の受注件数。</summary>
    public int MonthOrders { get; init; }
    /// <summary>未処理（受付・入金確認済）の注文件数。</summary>
    public int PendingOrders { get; init; }
    /// <summary>出荷準備中の注文件数。</summary>
    public int PreparingOrders { get; init; }
    /// <summary>会員数。</summary>
    public int CustomerCount { get; init; }
    /// <summary>公開中の商品数。</summary>
    public int PublishedProductCount { get; init; }
    /// <summary>承認待ちレビュー件数。</summary>
    public int PendingReviews { get; init; }
    /// <summary>未対応のお問い合わせ件数。</summary>
    public int OpenInquiries { get; init; }
    /// <summary>直近の注文。</summary>
    public List<Order> RecentOrders { get; init; } = [];
    /// <summary>在庫僅少・在庫切れの商品。</summary>
    public List<Product> LowStockProducts { get; init; } = [];
    /// <summary>直近 14 日の日別売上。</summary>
    public List<DailySales> DailySales { get; init; } = [];
}

/// <summary>日別売上。</summary>
/// <param name="Date">日付。</param>
/// <param name="Amount">売上金額。</param>
/// <param name="OrderCount">受注件数。</param>
public sealed record DailySales(DateTime Date, decimal Amount, int OrderCount);

/// <summary>商品別の売上。</summary>
/// <param name="ProductId">商品 ID。</param>
/// <param name="ProductCode">商品コード。</param>
/// <param name="ProductName">商品名。</param>
/// <param name="Quantity">販売数量。</param>
/// <param name="Amount">売上金額（税抜）。</param>
public sealed record ProductSales(int ProductId, string ProductCode, string ProductName, int Quantity, decimal Amount);

/// <summary>カテゴリ別の売上。</summary>
/// <param name="CategoryName">カテゴリ名。</param>
/// <param name="Quantity">販売数量。</param>
/// <param name="Amount">売上金額（税抜）。</param>
public sealed record CategorySales(string CategoryName, int Quantity, decimal Amount);

/// <summary>管理画面向けの参照・更新処理。</summary>
public class AdminService(EcShopDbContext db, PaymentService payments)
{
    /// <summary>管理トップのサマリを組み立てる。</summary>
    public async Task<AdminDashboard> GetDashboardAsync(CancellationToken ct = default)
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var salesStatuses = new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed };

        var sales = db.Orders.AsNoTracking().Where(o => salesStatuses.Contains(o.Status));

        var dailyRows = await sales
            .Where(o => o.OrderedAt >= today.AddDays(-13))
            .GroupBy(o => o.OrderedAt.Date)
            .Select(g => new { Date = g.Key, Amount = g.Sum(o => o.GrandTotal), OrderCount = g.Count() })
            .ToListAsync(ct);
        var daily = dailyRows.Select(r => new DailySales(r.Date, r.Amount, r.OrderCount)).ToList();

        // 売上のない日も 0 で埋めてグラフを連続させる。
        var filled = Enumerable.Range(0, 14)
            .Select(i => today.AddDays(-13 + i))
            .Select(d => daily.FirstOrDefault(x => x.Date == d) ?? new DailySales(d, 0m, 0))
            .ToList();

        return new AdminDashboard
        {
            TodaySales = await sales.Where(o => o.OrderedAt >= today && o.OrderedAt < today.AddDays(1))
                .SumAsync(o => (decimal?)o.GrandTotal, ct) ?? 0m,
            TodayOrders = await sales.CountAsync(o => o.OrderedAt >= today && o.OrderedAt < today.AddDays(1), ct),
            MonthSales = await sales.Where(o => o.OrderedAt >= monthStart)
                .SumAsync(o => (decimal?)o.GrandTotal, ct) ?? 0m,
            MonthOrders = await sales.CountAsync(o => o.OrderedAt >= monthStart, ct),
            PendingOrders = await db.Orders.CountAsync(o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Paid, ct),
            PreparingOrders = await db.Orders.CountAsync(o => o.Status == OrderStatus.Preparing, ct),
            CustomerCount = await db.Customers.CountAsync(ct),
            PublishedProductCount = await db.Products.CountAsync(p => p.IsPublished, ct),
            PendingReviews = await db.Reviews.CountAsync(r => r.Status == ReviewStatus.Pending, ct),
            OpenInquiries = await db.Inquiries.CountAsync(i => !i.IsHandled, ct),
            RecentOrders = await db.Orders.AsNoTracking().Include(o => o.Customer)
                .OrderByDescending(o => o.OrderedAt).Take(8).ToListAsync(ct),
            LowStockProducts = await db.Products.AsNoTracking().Include(p => p.Category)
                .Where(p => p.IsPublished && p.StockQty <= p.SafetyStockQty)
                .OrderBy(p => p.StockQty).Take(8).ToListAsync(ct),
            DailySales = filled,
        };
    }

    // ---------------- 商品 ----------------

    /// <summary>管理用の商品一覧（非公開も含む）。</summary>
    public async Task<PagedResult<Product>> SearchProductsAsync(
        string? keyword, int? categoryId, bool? published, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Products.AsNoTracking().Include(p => p.Category).AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(p => p.Name.Contains(kw) || p.Code.Contains(kw));
        }
        if (categoryId is { } cid) q = q.Where(p => p.CategoryId == cid);
        if (published is { } pub) q = q.Where(p => p.IsPublished == pub);

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(p => p.Code)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<Product> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    /// <summary>商品 1 件を取得する。</summary>
    public Task<Product?> GetProductAsync(int id, CancellationToken ct = default)
        => db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>商品を追加・更新する。在庫数の直接編集は行わず、在庫は入出庫で調整する。</summary>
    public async Task<ServiceResult<Product>> SaveProductAsync(Product input, string actor, CancellationToken ct = default)
    {
        var code = input.Code.Trim();
        if (string.IsNullOrWhiteSpace(code)) return ServiceResult<Product>.Fail("商品コードを入力してください。");
        if (input.UnitPrice < 0) return ServiceResult<Product>.Fail("単価は 0 以上で入力してください。");

        var duplicated = await db.Products.AnyAsync(p => p.Code == code && p.Id != input.Id, ct);
        if (duplicated) return ServiceResult<Product>.Fail("同じ商品コードが既に登録されています。");

        Product entity;
        var isNew = input.Id == 0;
        if (isNew)
        {
            entity = new Product { CreatedAt = DateTime.Now, StockQty = 0 };
            db.Products.Add(entity);
        }
        else
        {
            var found = await db.Products.FirstOrDefaultAsync(p => p.Id == input.Id, ct);
            if (found is null) return ServiceResult<Product>.Fail("商品が見つかりません。");
            entity = found;
        }

        entity.Code = code;
        entity.Name = input.Name.Trim();
        entity.ShortDescription = input.ShortDescription?.Trim();
        entity.Description = input.Description;
        entity.CategoryId = input.CategoryId;
        entity.Maker = input.Maker?.Trim();
        entity.UnitPrice = input.UnitPrice;
        entity.ListPrice = input.ListPrice;
        entity.TaxRate = input.TaxRate;
        entity.SafetyStockQty = input.SafetyStockQty;
        entity.MaxOrderQty = Math.Max(1, input.MaxOrderQty);
        entity.IsPublished = input.IsPublished;
        entity.IsFeatured = input.IsFeatured;
        entity.ImageUrl = string.IsNullOrWhiteSpace(input.ImageUrl) ? null : input.ImageUrl.Trim();
        entity.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync(ct);

        // 新規登録のときだけ、初期在庫を入庫として記録する。
        if (isNew && input.StockQty > 0)
            await AdjustStockAsync(entity.Id, input.StockQty, StockTransactionType.Receive, "初期在庫", actor, ct);

        return ServiceResult<Product>.Ok(entity);
    }

    /// <summary>商品の公開／非公開を切り替える。</summary>
    public async Task<ServiceResult> SetProductPublishedAsync(int productId, bool published, CancellationToken ct = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null) return ServiceResult.Fail("商品が見つかりません。");
        product.IsPublished = published;
        product.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>在庫を増減し、履歴を残す。</summary>
    public async Task<ServiceResult> AdjustStockAsync(
        int productId, int quantity, StockTransactionType type, string? note, string actor, CancellationToken ct = default)
    {
        if (quantity == 0) return ServiceResult.Fail("増減数を入力してください。");

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null) return ServiceResult.Fail("商品が見つかりません。");

        var newQty = product.StockQty + quantity;
        if (newQty < 0) return ServiceResult.Fail($"在庫がマイナスになります（現在 {product.StockQty} 個）。");

        product.StockQty = newQty;
        product.UpdatedAt = DateTime.Now;

        db.StockTransactions.Add(new StockTransaction
        {
            ProductId = productId,
            Type = type,
            Quantity = quantity,
            BalanceAfter = newQty,
            Note = note,
            CreatedBy = actor,
        });

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>在庫履歴。</summary>
    public Task<List<StockTransaction>> GetStockHistoryAsync(int productId, int take, CancellationToken ct = default)
        => db.StockTransactions.AsNoTracking().Where(s => s.ProductId == productId)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Take(take).ToListAsync(ct);

    // ---------------- カテゴリ ----------------

    /// <summary>カテゴリ一覧（非公開も含む）。</summary>
    public Task<List<Category>> GetCategoriesAsync(CancellationToken ct = default)
        => db.Categories.AsNoTracking().Include(c => c.Parent)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync(ct);

    /// <summary>カテゴリを追加・更新する。</summary>
    public async Task<ServiceResult> SaveCategoryAsync(Category input, CancellationToken ct = default)
    {
        var code = input.Code.Trim();
        if (string.IsNullOrWhiteSpace(code)) return ServiceResult.Fail("カテゴリコードを入力してください。");
        if (await db.Categories.AnyAsync(c => c.Code == code && c.Id != input.Id, ct))
            return ServiceResult.Fail("同じカテゴリコードが既に登録されています。");
        if (input.ParentId == input.Id && input.Id != 0)
            return ServiceResult.Fail("自分自身を親カテゴリには指定できません。");

        Category entity;
        if (input.Id == 0)
        {
            entity = new Category();
            db.Categories.Add(entity);
        }
        else
        {
            var found = await db.Categories.FirstOrDefaultAsync(c => c.Id == input.Id, ct);
            if (found is null) return ServiceResult.Fail("カテゴリが見つかりません。");
            entity = found;
        }

        entity.Code = code;
        entity.Name = input.Name.Trim();
        entity.ParentId = input.ParentId;
        entity.SortOrder = input.SortOrder;
        entity.IsActive = input.IsActive;

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>カテゴリを削除する。商品や子カテゴリが残っている場合は削除しない。</summary>
    public async Task<ServiceResult> DeleteCategoryAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return ServiceResult.Fail("カテゴリが見つかりません。");
        if (await db.Products.AnyAsync(p => p.CategoryId == id, ct))
            return ServiceResult.Fail("このカテゴリには商品が登録されているため削除できません。");
        if (await db.Categories.AnyAsync(c => c.ParentId == id, ct))
            return ServiceResult.Fail("子カテゴリが存在するため削除できません。");

        db.Categories.Remove(entity);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    // ---------------- 注文 ----------------

    /// <summary>管理用の注文検索。</summary>
    public async Task<PagedResult<Order>> SearchOrdersAsync(
        string? keyword, OrderStatus? status, DateTime? from, DateTime? to, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Orders.AsNoTracking().Include(o => o.Customer).Include(o => o.Payment).AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(o => o.OrderNo.Contains(kw) || o.ShipToName.Contains(kw) || o.Customer!.Email.Contains(kw));
        }
        if (status is { } st) q = q.Where(o => o.Status == st);
        if (from is { } f) q = q.Where(o => o.OrderedAt >= f.Date);
        if (to is { } t) q = q.Where(o => o.OrderedAt < t.Date.AddDays(1));

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(o => o.OrderedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<Order> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    /// <summary>注文 1 件を関連情報つきで取得する。</summary>
    public Task<Order?> GetOrderAsync(int id, CancellationToken ct = default)
        => db.Orders.AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .Include(o => o.Histories.OrderBy(h => h.ChangedAt))
            .Include(o => o.Payment!).ThenInclude(p => p.Transactions.OrderByDescending(t => t.Id))
            .FirstOrDefaultAsync(o => o.Id == id, ct);

    /// <summary>注文ステータスを変更する。キャンセル・返金は在庫とポイントも戻す。</summary>
    public async Task<ServiceResult> ChangeOrderStatusAsync(
        int orderId, OrderStatus to, string actor, string? note, string? trackingNo, CheckoutService checkout, CancellationToken ct = default)
    {
        var order = await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) return ServiceResult.Fail("注文が見つかりません。");

        if (!OrderWorkflow.CanTransition(order.Status, to))
            return ServiceResult.Fail($"「{OrderWorkflow.DisplayName(order.Status)}」から「{OrderWorkflow.DisplayName(to)}」へは変更できません。");

        if (OrderWorkflow.RestoresStock(to))
        {
            var customer = await db.Customers.FirstAsync(c => c.Id == order.CustomerId, ct);
            var result = await checkout.CancelCoreAsync(order, customer, note ?? OrderWorkflow.DisplayName(to), actor, ct);
            if (!result.Succeeded) return result;

            if (to == OrderStatus.Refunded)
            {
                order.Status = OrderStatus.Refunded;
                db.OrderStatusHistories.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    FromStatus = OrderStatus.Cancelled,
                    ToStatus = OrderStatus.Refunded,
                    ChangedBy = actor,
                    Note = note,
                });
                await db.SaveChangesAsync(ct);
            }
            return ServiceResult.Ok();
        }

        // ステータスの変更にあわせて決済側も進める。決済代行会社との通信を伴うため、
        // データベースを更新する前に済ませ、失敗した場合はステータスを変えない。
        var settlement = await SettlePaymentForStatusAsync(order, to, actor, ct);
        if (!settlement.Succeeded) return settlement;

        var from = order.Status;
        order.Status = to;
        switch (to)
        {
            case OrderStatus.Paid:
                order.PaidAt = DateTime.Now;
                break;
            case OrderStatus.Shipped:
                order.ShippedAt = DateTime.Now;
                if (!string.IsNullOrWhiteSpace(trackingNo)) order.TrackingNo = trackingNo.Trim();
                break;
            case OrderStatus.Completed:
                order.CompletedAt = DateTime.Now;
                break;
        }

        db.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            FromStatus = from,
            ToStatus = to,
            ChangedBy = actor,
            Note = note,
        });

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>
    /// 注文ステータスの変更にあわせて決済側を進める。
    /// 入金確認では入金の記録、出荷では売上の確定を行う。
    /// </summary>
    private async Task<ServiceResult> SettlePaymentForStatusAsync(
        Order order, OrderStatus to, string actor, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.OrderId == order.Id, ct);
        if (payment is null) return ServiceResult.Ok();

        switch (to)
        {
            // 銀行振込・代金引換は決済代行会社を経由しないため、入金確認の操作をそのまま記録する。
            case OrderStatus.Paid when payment.Type is PaymentType.BankTransfer or PaymentType.CashOnDelivery:
                return await payments.MarkOfflinePaidAsync(order.Id, actor, ct);

            // 出荷時に売上を確定する設定なら、ここで確定する。
            case OrderStatus.Shipped when payment.Status == PaymentStatus.Authorized:
                if (await payments.GetCaptureModeAsync(ct) == PaymentCaptureMode.OnShipment)
                    return await payments.CaptureAsync(order.Id, actor, ct);
                return ServiceResult.Ok();

            // 代金引換は配送時に現金を回収するため、完了の時点で入金済みとする。
            case OrderStatus.Completed when payment.Type == PaymentType.CashOnDelivery
                                            && payment.Status != PaymentStatus.Captured:
                return await payments.MarkOfflinePaidAsync(order.Id, actor, ct);

            default:
                return ServiceResult.Ok();
        }
    }

    /// <summary>管理メモを保存する。</summary>
    public async Task<ServiceResult> SaveAdminNoteAsync(int orderId, string? note, CancellationToken ct = default)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) return ServiceResult.Fail("注文が見つかりません。");
        order.AdminNote = note;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    // ---------------- 会員 ----------------

    /// <summary>会員検索。</summary>
    public async Task<PagedResult<Customer>> SearchCustomersAsync(string? keyword, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(c => c.Name.Contains(kw) || c.Email.Contains(kw) || (c.Phone != null && c.Phone.Contains(kw)));
        }
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<Customer> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    /// <summary>会員 1 件と注文履歴。</summary>
    public async Task<(Customer? Customer, List<Order> Orders)> GetCustomerAsync(int id, CancellationToken ct = default)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return (null, []);
        var orders = await db.Orders.AsNoTracking().Where(o => o.CustomerId == id)
            .OrderByDescending(o => o.OrderedAt).Take(20).ToListAsync(ct);
        return (customer, orders);
    }

    /// <summary>会員の利用可否を切り替える。</summary>
    public async Task<ServiceResult> SetCustomerActiveAsync(int id, bool active, CancellationToken ct = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return ServiceResult.Fail("会員が見つかりません。");
        customer.IsActive = active;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>ポイントを手動で調整する。</summary>
    public async Task<ServiceResult> AdjustPointsAsync(int customerId, int points, string note, CancellationToken ct = default)
    {
        if (points == 0) return ServiceResult.Fail("増減ポイントを入力してください。");
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null) return ServiceResult.Fail("会員が見つかりません。");
        if (customer.PointBalance + points < 0) return ServiceResult.Fail("ポイント残高がマイナスになります。");

        customer.PointBalance += points;
        db.PointTransactions.Add(new PointTransaction
        {
            CustomerId = customerId,
            Type = PointTransactionType.Adjust,
            Points = points,
            BalanceAfter = customer.PointBalance,
            Note = note,
        });
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    // ---------------- クーポン・レビュー・お問い合わせ ----------------

    /// <summary>クーポン一覧。</summary>
    public Task<List<Coupon>> GetCouponsAsync(CancellationToken ct = default)
        => db.Coupons.AsNoTracking().OrderByDescending(c => c.ValidTo).ToListAsync(ct);

    /// <summary>クーポンを追加・更新する。</summary>
    public async Task<ServiceResult> SaveCouponAsync(Coupon input, CancellationToken ct = default)
    {
        var code = input.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code)) return ServiceResult.Fail("クーポンコードを入力してください。");
        if (await db.Coupons.AnyAsync(c => c.Code == code && c.Id != input.Id, ct))
            return ServiceResult.Fail("同じクーポンコードが既に登録されています。");
        if (input.ValidTo < input.ValidFrom) return ServiceResult.Fail("有効期限の指定が逆になっています。");

        Coupon entity;
        if (input.Id == 0)
        {
            entity = new Coupon();
            db.Coupons.Add(entity);
        }
        else
        {
            var found = await db.Coupons.FirstOrDefaultAsync(c => c.Id == input.Id, ct);
            if (found is null) return ServiceResult.Fail("クーポンが見つかりません。");
            entity = found;
        }

        entity.Code = code;
        entity.Name = input.Name.Trim();
        entity.DiscountType = input.DiscountType;
        entity.DiscountValue = input.DiscountValue;
        entity.MinOrderAmount = input.MinOrderAmount;
        entity.MaxDiscountAmount = input.MaxDiscountAmount;
        entity.ValidFrom = input.ValidFrom;
        entity.ValidTo = input.ValidTo;
        entity.UsageLimit = input.UsageLimit;
        entity.PerCustomerLimit = input.PerCustomerLimit;
        entity.IsActive = input.IsActive;

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>レビュー一覧（状態で絞り込み可）。</summary>
    public Task<List<Review>> GetReviewsAsync(ReviewStatus? status, CancellationToken ct = default)
    {
        var q = db.Reviews.AsNoTracking().Include(r => r.Product).Include(r => r.Customer).AsQueryable();
        if (status is { } s) q = q.Where(r => r.Status == s);
        return q.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
    }

    /// <summary>レビューの公開状態を変更する。</summary>
    public async Task<ServiceResult> SetReviewStatusAsync(int reviewId, ReviewStatus status, CancellationToken ct = default)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId, ct);
        if (review is null) return ServiceResult.Fail("レビューが見つかりません。");
        review.Status = status;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>お問い合わせ一覧。</summary>
    public Task<List<Inquiry>> GetInquiriesAsync(bool? handled, CancellationToken ct = default)
    {
        var q = db.Inquiries.AsNoTracking().AsQueryable();
        if (handled is { } h) q = q.Where(i => i.IsHandled == h);
        return q.OrderByDescending(i => i.CreatedAt).Take(200).ToListAsync(ct);
    }

    /// <summary>お問い合わせに対応記録を残す。</summary>
    public async Task<ServiceResult> HandleInquiryAsync(int id, string? replyNote, CancellationToken ct = default)
    {
        var inquiry = await db.Inquiries.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (inquiry is null) return ServiceResult.Fail("お問い合わせが見つかりません。");
        inquiry.IsHandled = true;
        inquiry.ReplyNote = replyNote;
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    // ---------------- 売上レポート ----------------

    /// <summary>期間内の日別売上。</summary>
    public async Task<List<DailySales>> GetDailySalesAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var statuses = new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed };
        var rows = await db.Orders.AsNoTracking()
            .Where(o => statuses.Contains(o.Status) && o.OrderedAt >= from.Date && o.OrderedAt < to.Date.AddDays(1))
            .GroupBy(o => o.OrderedAt.Date)
            .Select(g => new { Date = g.Key, Amount = g.Sum(o => o.GrandTotal), OrderCount = g.Count() })
            .ToListAsync(ct);

        return rows.OrderBy(r => r.Date)
            .Select(r => new DailySales(r.Date, r.Amount, r.OrderCount)).ToList();
    }

    /// <summary>期間内の商品別売上。</summary>
    public async Task<List<ProductSales>> GetProductSalesAsync(DateTime from, DateTime to, int take, CancellationToken ct = default)
    {
        var statuses = new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed };

        // 集計は SQL 側で行い、レコード型への詰め替えだけを取得後に行う
        // （位置指定のコンストラクタは EF Core が SQL に変換できないため）。
        var rows = await db.OrderItems.AsNoTracking()
            .Where(oi => statuses.Contains(oi.Order!.Status)
                         && oi.Order.OrderedAt >= from.Date && oi.Order.OrderedAt < to.Date.AddDays(1))
            .GroupBy(oi => new { oi.ProductId, oi.ProductCode, oi.ProductName })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.ProductCode,
                g.Key.ProductName,
                Quantity = g.Sum(x => x.Quantity),
                Amount = g.Sum(x => x.LineAmountExcludingTax),
            })
            .OrderByDescending(x => x.Amount).Take(take).ToListAsync(ct);

        return rows
            .Select(r => new ProductSales(r.ProductId, r.ProductCode, r.ProductName, r.Quantity, r.Amount))
            .ToList();
    }

    /// <summary>期間内のカテゴリ別売上。</summary>
    public async Task<List<CategorySales>> GetCategorySalesAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var statuses = new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed };

        var rows = await db.OrderItems.AsNoTracking()
            .Where(oi => statuses.Contains(oi.Order!.Status)
                         && oi.Order.OrderedAt >= from.Date && oi.Order.OrderedAt < to.Date.AddDays(1))
            .GroupBy(oi => oi.Product!.Category!.Name)
            .Select(g => new
            {
                CategoryName = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                Amount = g.Sum(x => x.LineAmountExcludingTax),
            })
            .OrderByDescending(x => x.Amount).ToListAsync(ct);

        return rows.Select(r => new CategorySales(r.CategoryName, r.Quantity, r.Amount)).ToList();
    }

    /// <summary>期間内の受注を CSV（Shift_JIS 想定の列構成）で書き出す。</summary>
    public async Task<string> ExportOrdersCsvAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var orders = await db.Orders.AsNoTracking().Include(o => o.Customer).Include(o => o.Items)
            .Where(o => o.OrderedAt >= from.Date && o.OrderedAt < to.Date.AddDays(1))
            .OrderBy(o => o.OrderedAt).ToListAsync(ct);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("注文番号,注文日時,ステータス,会員メール,お届け先氏名,お届け先住所,配送方法,支払方法,商品計(税抜),クーポン割引,消費税,送料,手数料,利用ポイント,請求金額,商品コード,商品名,単価,数量,明細金額");

        foreach (var o in orders)
        {
            foreach (var i in o.Items)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    Csv(o.OrderNo), Csv(o.OrderedAt.ToString("yyyy/MM/dd HH:mm")), Csv(OrderWorkflow.DisplayName(o.Status)),
                    Csv(o.Customer?.Email), Csv(o.ShipToName), Csv(o.ShipToFullAddress),
                    Csv(o.ShippingMethodName), Csv(o.PaymentMethodName),
                    o.SubtotalExcludingTax.ToString("0"), o.CouponDiscount.ToString("0"), o.TaxTotal.ToString("0"),
                    o.ShippingFee.ToString("0"), o.PaymentFee.ToString("0"), o.PointsUsed.ToString(),
                    o.GrandTotal.ToString("0"),
                    Csv(i.ProductCode), Csv(i.ProductName), i.UnitPrice.ToString("0"), i.Quantity.ToString(),
                    i.LineAmountExcludingTax.ToString("0"),
                }));
            }
        }
        return sb.ToString();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var needsQuote = value.Contains(',') || value.Contains('"') || value.Contains('\n');
        var escaped = value.Replace("\"", "\"\"");
        return needsQuote ? $"\"{escaped}\"" : escaped;
    }
}
