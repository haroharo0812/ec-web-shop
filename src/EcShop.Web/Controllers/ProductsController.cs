using EcShop.Core.Data;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>商品の一覧・詳細・レビュー投稿。</summary>
public class ProductsController(
    CatalogService catalog,
    AccountService accounts,
    SettingsService settings,
    EcShopDbContext db) : Controller
{
    /// <summary>商品一覧（検索・絞り込み・並び替え）。</summary>
    public async Task<IActionResult> Index(
        string? keyword, int? categoryId, decimal? minPrice, decimal? maxPrice,
        bool inStockOnly = false, ProductSort sort = ProductSort.Recommended, int page = 1)
    {
        var query = new ProductQuery
        {
            Keyword = keyword,
            CategoryId = categoryId,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            InStockOnly = inStockOnly,
            Sort = sort,
            Page = page,
            PageSize = 12,
        };

        var selected = categoryId is { } cid
            ? await db.Categories.AsNoTracking().Include(c => c.Parent).FirstOrDefaultAsync(c => c.Id == cid)
            : null;

        ViewData["Keyword"] = keyword;
        ViewData["Title"] = selected?.Name
            ?? (string.IsNullOrWhiteSpace(keyword) ? "すべての商品" : $"「{keyword}」の検索結果");

        return View(new ProductListViewModel
        {
            Result = await catalog.SearchAsync(query),
            Categories = await catalog.GetCategoryTreeAsync(),
            SelectedCategory = selected,
            Keyword = keyword,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            InStockOnly = inStockOnly,
            Sort = sort,
        });
    }

    /// <summary>商品詳細。</summary>
    public async Task<IActionResult> Details(int id)
    {
        var product = await catalog.GetPublishedProductAsync(id);
        if (product is null) return NotFound();

        var customerId = User.GetCustomerId();
        var (average, count) = await catalog.GetRatingSummaryAsync(id);

        var canReview = false;
        var isFavorite = false;
        if (customerId is { } cid)
        {
            isFavorite = await accounts.IsFavoriteAsync(cid, id);
            var alreadyReviewed = await db.Reviews.AsNoTracking().AnyAsync(r => r.ProductId == id && r.CustomerId == cid);
            canReview = !alreadyReviewed && await catalog.HasPurchasedAsync(cid, id);
        }

        var normal = await db.ShippingMethods.AsNoTracking()
            .Where(s => s.IsActive && s.FreeShippingThreshold > 0)
            .OrderBy(s => s.SortOrder).FirstOrDefaultAsync();

        var parent = product.Category?.ParentId is { } pid
            ? await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == pid)
            : null;

        ViewData["Title"] = product.Name;

        return View(new ProductDetailViewModel
        {
            Product = product,
            Reviews = await catalog.GetApprovedReviewsAsync(id),
            AverageRating = average,
            ReviewCount = count,
            Related = await catalog.GetRelatedAsync(product, 4),
            IsFavorite = isFavorite,
            CanReview = canReview,
            IsLoggedIn = customerId is not null,
            FreeShippingThreshold = normal?.FreeShippingThreshold ?? 0m,
            PointEarnRate = await settings.GetPointEarnRateAsync(),
            ParentCategory = parent,
        });
    }

    /// <summary>レビューを投稿する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Microsoft.AspNetCore.Authorization.Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Review(ReviewFormViewModel form)
    {
        var customerId = User.GetCustomerId();
        if (customerId is null) return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Details), new { id = form.ProductId });
        }

        if (!await catalog.HasPurchasedAsync(customerId.Value, form.ProductId))
        {
            TempData["Error"] = "レビューはご購入いただいた商品にのみ投稿できます。";
            return RedirectToAction(nameof(Details), new { id = form.ProductId });
        }

        var autoApprove = await settings.GetBoolAsync(SettingsService.KeyAutoApproveReview, false);
        var result = await catalog.PostReviewAsync(
            customerId.Value, form.ProductId, form.Rating, form.Title, form.Body, autoApprove);

        if (result.Succeeded)
            TempData["Success"] = autoApprove
                ? "レビューを投稿しました。ありがとうございました。"
                : "レビューを受け付けました。確認後に公開されます。";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Details), new { id = form.ProductId });
    }
}
