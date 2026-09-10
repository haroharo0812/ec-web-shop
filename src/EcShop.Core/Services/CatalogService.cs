using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>商品一覧の検索条件。</summary>
public sealed class ProductQuery
{
    /// <summary>キーワード（商品名・商品コード・メーカーの部分一致）。</summary>
    public string? Keyword { get; init; }

    /// <summary>カテゴリ ID。大分類を指定すると配下の小分類も含める。</summary>
    public int? CategoryId { get; init; }

    /// <summary>下限価格（税込）。</summary>
    public decimal? MinPrice { get; init; }

    /// <summary>上限価格（税込）。</summary>
    public decimal? MaxPrice { get; init; }

    /// <summary>在庫ありのみに絞るか。</summary>
    public bool InStockOnly { get; init; }

    /// <summary>並び替え。</summary>
    public ProductSort Sort { get; init; } = ProductSort.Recommended;

    /// <summary>ページ番号（1 始まり）。</summary>
    public int Page { get; init; } = 1;

    /// <summary>1 ページの件数。</summary>
    public int PageSize { get; init; } = 12;
}

/// <summary>一覧表示用の商品情報（平均評価とレビュー件数を含む）。</summary>
public sealed class ProductListItem
{
    /// <summary>商品。</summary>
    public required Product Product { get; init; }
    /// <summary>公開済みレビューの平均評価。</summary>
    public double AverageRating { get; init; }
    /// <summary>公開済みレビューの件数。</summary>
    public int ReviewCount { get; init; }
}

/// <summary>商品・カテゴリ・レビューの参照を担当する。</summary>
public class CatalogService(EcShopDbContext db)
{
    /// <summary>公開中のカテゴリを親子構造で取得する。</summary>
    public async Task<List<Category>> GetCategoryTreeAsync(CancellationToken ct = default)
    {
        var all = await db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .ToListAsync(ct);

        var byId = all.ToDictionary(c => c.Id);
        foreach (var c in all)
        {
            c.Children.Clear();
        }
        foreach (var c in all.Where(c => c.ParentId.HasValue))
        {
            if (byId.TryGetValue(c.ParentId!.Value, out var parent)) parent.Children.Add(c);
        }
        return all.Where(c => c.ParentId is null).ToList();
    }

    /// <summary>指定カテゴリと、その配下のカテゴリ ID を返す。</summary>
    public async Task<List<int>> ExpandCategoryIdsAsync(int categoryId, CancellationToken ct = default)
    {
        var ids = new List<int> { categoryId };
        var children = await db.Categories.AsNoTracking()
            .Where(c => c.ParentId == categoryId).Select(c => c.Id).ToListAsync(ct);
        ids.AddRange(children);
        return ids;
    }

    /// <summary>条件に一致する公開商品をページングして取得する。</summary>
    public async Task<PagedResult<ProductListItem>> SearchAsync(ProductQuery query, CancellationToken ct = default)
    {
        var q = db.Products.AsNoTracking().Where(p => p.IsPublished);

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = query.Keyword.Trim();
            q = q.Where(p => p.Name.Contains(kw) || p.Code.Contains(kw)
                             || (p.Maker != null && p.Maker.Contains(kw))
                             || (p.ShortDescription != null && p.ShortDescription.Contains(kw)));
        }

        if (query.CategoryId is { } catId)
        {
            var ids = await ExpandCategoryIdsAsync(catId, ct);
            q = q.Where(p => ids.Contains(p.CategoryId));
        }

        // 価格の絞り込みは利用者から見える税込価格で行う。
        if (query.MinPrice is { } min)
            q = q.Where(p => p.UnitPrice * (1 + p.TaxRate) >= min);
        if (query.MaxPrice is { } max)
            q = q.Where(p => p.UnitPrice * (1 + p.TaxRate) <= max);

        if (query.InStockOnly)
            q = q.Where(p => p.StockQty > 0);

        var totalCount = await q.CountAsync(ct);

        q = query.Sort switch
        {
            ProductSort.Newest => q.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id),
            ProductSort.PriceAsc => q.OrderBy(p => p.UnitPrice).ThenBy(p => p.Id),
            ProductSort.PriceDesc => q.OrderByDescending(p => p.UnitPrice).ThenBy(p => p.Id),
            ProductSort.RatingDesc => q
                .OrderByDescending(p => p.Reviews.Where(r => r.Status == ReviewStatus.Approved)
                    .Select(r => (double?)r.Rating).Average() ?? 0)
                .ThenBy(p => p.Id),
            _ => q.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
        };

        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);

        var items = await q
            .Include(p => p.Category)
            .Skip((page - 1) * size).Take(size)
            .Select(p => new ProductListItem
            {
                Product = p,
                AverageRating = p.Reviews.Where(r => r.Status == ReviewStatus.Approved)
                    .Select(r => (double?)r.Rating).Average() ?? 0,
                ReviewCount = p.Reviews.Count(r => r.Status == ReviewStatus.Approved),
            })
            .ToListAsync(ct);

        return new PagedResult<ProductListItem>
        {
            Items = items,
            Page = page,
            PageSize = size,
            TotalCount = totalCount,
        };
    }

    /// <summary>トップページ用のおすすめ商品。</summary>
    public Task<List<Product>> GetFeaturedAsync(int count, CancellationToken ct = default)
        => db.Products.AsNoTracking().Include(p => p.Category)
            .Where(p => p.IsPublished && p.IsFeatured)
            .OrderByDescending(p => p.UpdatedAt).Take(count).ToListAsync(ct);

    /// <summary>トップページ用の新着商品。</summary>
    public Task<List<Product>> GetNewArrivalsAsync(int count, CancellationToken ct = default)
        => db.Products.AsNoTracking().Include(p => p.Category)
            .Where(p => p.IsPublished)
            .OrderByDescending(p => p.CreatedAt).Take(count).ToListAsync(ct);

    /// <summary>売れ筋商品（完了系ステータスの注文数量の多い順）。</summary>
    public async Task<List<Product>> GetBestSellersAsync(int count, CancellationToken ct = default)
    {
        var ranked = await db.OrderItems.AsNoTracking()
            .Where(oi => oi.Order!.Status != OrderStatus.Cancelled && oi.Order.Status != OrderStatus.Refunded)
            .GroupBy(oi => oi.ProductId)
            .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .OrderByDescending(x => x.Qty).Take(count)
            .ToListAsync(ct);

        var ids = ranked.Select(r => r.ProductId).ToList();
        var products = await db.Products.AsNoTracking().Include(p => p.Category)
            .Where(p => ids.Contains(p.Id) && p.IsPublished).ToListAsync(ct);

        return ranked
            .Select(r => products.FirstOrDefault(p => p.Id == r.ProductId))
            .Where(p => p is not null).Select(p => p!).ToList();
    }

    /// <summary>商品詳細を取得する。非公開商品は null を返す。</summary>
    public Task<Product?> GetPublishedProductAsync(int id, CancellationToken ct = default)
        => db.Products.AsNoTracking().Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id && p.IsPublished, ct);

    /// <summary>同一カテゴリの関連商品。</summary>
    public Task<List<Product>> GetRelatedAsync(Product product, int count, CancellationToken ct = default)
        => db.Products.AsNoTracking()
            .Where(p => p.IsPublished && p.CategoryId == product.CategoryId && p.Id != product.Id)
            .OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
            .Take(count).ToListAsync(ct);

    /// <summary>公開済みレビューを新しい順に取得する。</summary>
    public Task<List<Review>> GetApprovedReviewsAsync(int productId, CancellationToken ct = default)
        => db.Reviews.AsNoTracking().Include(r => r.Customer)
            .Where(r => r.ProductId == productId && r.Status == ReviewStatus.Approved)
            .OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    /// <summary>公開済みレビューの平均評価と件数。</summary>
    public async Task<(double Average, int Count)> GetRatingSummaryAsync(int productId, CancellationToken ct = default)
    {
        var stats = await db.Reviews.AsNoTracking()
            .Where(r => r.ProductId == productId && r.Status == ReviewStatus.Approved)
            .GroupBy(r => 1)
            .Select(g => new { Avg = g.Average(r => (double)r.Rating), Count = g.Count() })
            .FirstOrDefaultAsync(ct);
        return stats is null ? (0d, 0) : (stats.Avg, stats.Count);
    }

    /// <summary>会員がその商品を購入済みか（レビュー投稿の可否判定に使う）。</summary>
    public Task<bool> HasPurchasedAsync(int customerId, int productId, CancellationToken ct = default)
        => db.OrderItems.AsNoTracking().AnyAsync(oi =>
            oi.ProductId == productId &&
            oi.Order!.CustomerId == customerId &&
            oi.Order.Status != OrderStatus.Cancelled, ct);

    /// <summary>レビューを投稿する。1 商品につき 1 会員 1 件まで。</summary>
    public async Task<ServiceResult> PostReviewAsync(
        int customerId, int productId, int rating, string title, string body, bool autoApprove,
        CancellationToken ct = default)
    {
        if (rating is < 1 or > 5) return ServiceResult.Fail("評価は 1〜5 の範囲で選択してください。");

        var exists = await db.Reviews.AnyAsync(r => r.ProductId == productId && r.CustomerId == customerId, ct);
        if (exists) return ServiceResult.Fail("この商品には既にレビューを投稿済みです。");

        if (!await db.Products.AnyAsync(p => p.Id == productId && p.IsPublished, ct))
            return ServiceResult.Fail("対象の商品が見つかりません。");

        db.Reviews.Add(new Review
        {
            ProductId = productId,
            CustomerId = customerId,
            Rating = rating,
            Title = title.Trim(),
            Body = body.Trim(),
            Status = autoApprove ? ReviewStatus.Approved : ReviewStatus.Pending,
        });
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }
}
