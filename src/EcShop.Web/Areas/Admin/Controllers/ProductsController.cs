using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>商品マスタと在庫の管理。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class ProductsController(AdminService admin) : Controller
{
    /// <summary>商品一覧。</summary>
    public async Task<IActionResult> Index(string? keyword, int? categoryId, bool? published, int page = 1)
    {
        ViewData["Title"] = "商品一覧";
        ViewBag.Keyword = keyword;
        ViewBag.CategoryId = categoryId;
        ViewBag.Published = published;
        ViewBag.Categories = await admin.GetCategoriesAsync();

        return View(await admin.SearchProductsAsync(keyword, categoryId, published, Math.Max(1, page), 20));
    }

    /// <summary>商品の登録・編集画面。</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        var product = id is { } productId
            ? await admin.GetProductAsync(productId)
            : new Product { TaxRate = 0.10m, MaxOrderQty = 10, SafetyStockQty = 5, IsPublished = true };

        if (product is null) return NotFound();

        ViewData["Title"] = id is null ? "商品の新規登録" : $"商品の編集：{product.Name}";
        ViewBag.Categories = await admin.GetCategoriesAsync();
        ViewBag.StockHistory = id is { } pid ? await admin.GetStockHistoryAsync(pid, 20) : [];
        return View(product);
    }

    /// <summary>商品を保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Product model)
    {
        ModelState.Remove(nameof(Product.Category));
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = model.Id == 0 ? "商品の新規登録" : "商品の編集";
            ViewBag.Categories = await admin.GetCategoriesAsync();
            ViewBag.StockHistory = model.Id > 0 ? await admin.GetStockHistoryAsync(model.Id, 20) : [];
            return View(model);
        }

        var result = await admin.SaveProductAsync(model, User.Identity?.Name ?? "admin");
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            ViewData["Title"] = model.Id == 0 ? "商品の新規登録" : "商品の編集";
            ViewBag.Categories = await admin.GetCategoriesAsync();
            ViewBag.StockHistory = model.Id > 0 ? await admin.GetStockHistoryAsync(model.Id, 20) : [];
            return View(model);
        }

        TempData["Success"] = "商品を保存しました。";
        return RedirectToAction(nameof(Edit), new { id = result.Value!.Id });
    }

    /// <summary>公開／非公開を切り替える。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePublish(int id, bool published, string? returnUrl)
    {
        var result = await admin.SetProductPublishedAsync(id, published);
        if (result.Succeeded) TempData["Success"] = published ? "商品を公開しました。" : "商品を非公開にしました。";
        else TempData["Error"] = result.Error;

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>在庫を入出庫する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Stock(int id, int quantity, StockTransactionType type, string? note)
    {
        // 出庫・調整はマイナス方向として扱えるよう、入力値の符号をそのまま使う。
        var result = await admin.AdjustStockAsync(id, quantity, type, note, User.Identity?.Name ?? "admin");
        if (result.Succeeded) TempData["Success"] = "在庫を更新しました。";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Edit), new { id });
    }
}
