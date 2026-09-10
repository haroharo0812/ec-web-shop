using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>カテゴリマスタの管理。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class CategoriesController(AdminService admin) : Controller
{
    /// <summary>カテゴリ一覧。</summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "カテゴリ管理";
        return View(await admin.GetCategoriesAsync());
    }

    /// <summary>カテゴリの編集画面。</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        var categories = await admin.GetCategoriesAsync();
        var model = id is { } cid
            ? categories.FirstOrDefault(c => c.Id == cid)
            : new Category { IsActive = true, SortOrder = (categories.Count + 1) * 10 };

        if (model is null) return NotFound();

        ViewData["Title"] = id is null ? "カテゴリの新規登録" : $"カテゴリの編集：{model.Name}";
        ViewBag.Categories = categories;
        return View(model);
    }

    /// <summary>カテゴリを保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Category model)
    {
        ModelState.Remove(nameof(Category.Parent));
        if (ModelState.IsValid)
        {
            var result = await admin.SaveCategoryAsync(model);
            if (result.Succeeded)
            {
                TempData["Success"] = "カテゴリを保存しました。";
                return RedirectToAction(nameof(Index));
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }

        ViewData["Title"] = model.Id == 0 ? "カテゴリの新規登録" : "カテゴリの編集";
        ViewBag.Categories = await admin.GetCategoriesAsync();
        return View(model);
    }

    /// <summary>カテゴリを削除する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await admin.DeleteCategoryAsync(id);
        if (result.Succeeded) TempData["Success"] = "カテゴリを削除しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>会員の照会と調整。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class CustomersController(AdminService admin) : Controller
{
    /// <summary>会員一覧。</summary>
    public async Task<IActionResult> Index(string? keyword, int page = 1)
    {
        ViewData["Title"] = "会員一覧";
        ViewBag.Keyword = keyword;
        return View(await admin.SearchCustomersAsync(keyword, Math.Max(1, page), 20));
    }

    /// <summary>会員の詳細。</summary>
    public async Task<IActionResult> Details(int id)
    {
        var (customer, orders) = await admin.GetCustomerAsync(id);
        if (customer is null) return NotFound();

        ViewData["Title"] = $"会員詳細：{customer.Name}";
        ViewBag.Orders = orders;
        return View(customer);
    }

    /// <summary>会員の利用可否を切り替える。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id, bool active)
    {
        var result = await admin.SetCustomerActiveAsync(id, active);
        if (result.Succeeded) TempData["Success"] = active ? "会員を有効にしました。" : "会員を無効にしました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>ポイントを調整する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Administrator)]
    public async Task<IActionResult> AdjustPoints(int id, int points, string note)
    {
        var result = await admin.AdjustPointsAsync(id, points, string.IsNullOrWhiteSpace(note) ? "管理者による調整" : note);
        if (result.Succeeded) TempData["Success"] = "ポイントを調整しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }
}

/// <summary>クーポンの管理。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class CouponsController(AdminService admin) : Controller
{
    /// <summary>クーポン一覧。</summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "クーポン管理";
        return View(await admin.GetCouponsAsync());
    }

    /// <summary>クーポンの編集画面。</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        var coupons = await admin.GetCouponsAsync();
        var model = id is { } cid
            ? coupons.FirstOrDefault(c => c.Id == cid)
            : new Coupon
            {
                IsActive = true,
                ValidFrom = DateTime.Today,
                ValidTo = DateTime.Today.AddMonths(1),
                PerCustomerLimit = 1,
                DiscountType = DiscountType.FixedAmount,
            };

        if (model is null) return NotFound();

        ViewData["Title"] = id is null ? "クーポンの新規登録" : $"クーポンの編集：{model.Code}";
        return View(model);
    }

    /// <summary>クーポンを保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Coupon model)
    {
        if (ModelState.IsValid)
        {
            var result = await admin.SaveCouponAsync(model);
            if (result.Succeeded)
            {
                TempData["Success"] = "クーポンを保存しました。";
                return RedirectToAction(nameof(Index));
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }

        ViewData["Title"] = model.Id == 0 ? "クーポンの新規登録" : "クーポンの編集";
        return View(model);
    }
}

/// <summary>レビューの承認・非公開。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class ReviewsController(AdminService admin) : Controller
{
    /// <summary>レビュー一覧。</summary>
    public async Task<IActionResult> Index(ReviewStatus? status)
    {
        ViewData["Title"] = "レビュー管理";
        ViewBag.Status = status;
        return View(await admin.GetReviewsAsync(status));
    }

    /// <summary>公開状態を変更する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int id, ReviewStatus status, ReviewStatus? filter)
    {
        var result = await admin.SetReviewStatusAsync(id, status);
        if (result.Succeeded) TempData["Success"] = "レビューの公開状態を変更しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index), new { status = filter });
    }
}

/// <summary>お問い合わせの管理。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class InquiriesController(AdminService admin) : Controller
{
    /// <summary>お問い合わせ一覧。</summary>
    public async Task<IActionResult> Index(bool? handled)
    {
        ViewData["Title"] = "お問い合わせ";
        ViewBag.Handled = handled;
        return View(await admin.GetInquiriesAsync(handled));
    }

    /// <summary>対応済みにする。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Handle(int id, string? replyNote)
    {
        var result = await admin.HandleInquiryAsync(id, replyNote);
        if (result.Succeeded) TempData["Success"] = "対応記録を保存しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>売上レポート。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class ReportsController(AdminService admin) : Controller
{
    /// <summary>期間を指定した売上集計。</summary>
    public async Task<IActionResult> Index(DateTime? from, DateTime? to)
    {
        var start = from ?? DateTime.Today.AddDays(-29);
        var end = to ?? DateTime.Today;

        ViewData["Title"] = "売上レポート";
        ViewBag.From = start;
        ViewBag.To = end;
        ViewBag.ProductSales = await admin.GetProductSalesAsync(start, end, 20);
        ViewBag.CategorySales = await admin.GetCategorySalesAsync(start, end);

        return View(await admin.GetDailySalesAsync(start, end));
    }
}

/// <summary>サイト設定（管理者のみ）。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Administrator)]
public class SettingsController(SettingsService settings) : Controller
{
    /// <summary>設定一覧。</summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "サイト設定";
        return View(await settings.ListAsync());
    }

    /// <summary>設定値を保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string key, string value)
    {
        await settings.SetAsync(key, value ?? "");
        TempData["Success"] = $"設定「{key}」を保存しました。";
        return RedirectToAction(nameof(Index));
    }
}
