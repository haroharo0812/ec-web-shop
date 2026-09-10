using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>トップページと案内ページ。</summary>
public class HomeController(
    CatalogService catalog,
    SettingsService settings,
    AccountService accounts,
    EcShopDbContext db) : Controller
{
    /// <summary>トップページ。</summary>
    public async Task<IActionResult> Index()
    {
        var normal = await db.ShippingMethods.AsNoTracking()
            .Where(s => s.IsActive && s.FreeShippingThreshold > 0)
            .OrderBy(s => s.SortOrder).FirstOrDefaultAsync();

        var model = new HomeViewModel
        {
            Featured = await catalog.GetFeaturedAsync(8),
            NewArrivals = await catalog.GetNewArrivalsAsync(8),
            BestSellers = await catalog.GetBestSellersAsync(4),
            Coupons = await db.Coupons.AsNoTracking()
                .Where(c => c.IsActive && c.ValidFrom <= DateTime.Now && c.ValidTo >= DateTime.Now)
                .OrderBy(c => c.ValidTo).Take(3).ToListAsync(),
            FreeShippingThreshold = normal?.FreeShippingThreshold ?? 0m,
            PointEarnRate = await settings.GetPointEarnRateAsync(),
        };
        return View(model);
    }

    /// <summary>ご利用ガイド。</summary>
    public async Task<IActionResult> Guide()
    {
        ViewData["Title"] = "ご利用ガイド";
        ViewBag.ShippingMethods = await db.ShippingMethods.AsNoTracking()
            .Where(s => s.IsActive).OrderBy(s => s.SortOrder).ToListAsync();
        ViewBag.PaymentMethods = await db.PaymentMethods.AsNoTracking()
            .Where(p => p.IsActive).OrderBy(p => p.SortOrder).ToListAsync();
        ViewBag.PointEarnRate = await settings.GetPointEarnRateAsync();
        return View();
    }

    /// <summary>お問い合わせフォーム。</summary>
    [HttpGet]
    public IActionResult Contact()
    {
        ViewData["Title"] = "お問い合わせ";
        var model = new ContactViewModel();
        if (User.GetCustomerId() is not null)
        {
            model.Name = User.GetDisplayName() ?? "";
            model.Email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "";
        }
        return View(model);
    }

    /// <summary>お問い合わせの送信。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(ContactViewModel model)
    {
        ViewData["Title"] = "お問い合わせ";
        if (!ModelState.IsValid) return View(model);

        await accounts.SubmitInquiryAsync(new Inquiry
        {
            CustomerId = User.GetCustomerId(),
            Name = model.Name.Trim(),
            Email = model.Email.Trim(),
            Subject = model.Subject.Trim(),
            Body = model.Body.Trim(),
        });

        TempData["Success"] = "お問い合わせを受け付けました。担当者よりご連絡いたします。";
        return RedirectToAction(nameof(Contact));
    }

    /// <summary>エラーページ。</summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        ViewData["Title"] = "エラー";
        return View();
    }

    /// <summary>404 などのステータスコードに応じた案内。</summary>
    [Route("home/status/{code:int}")]
    public IActionResult Status(int code)
    {
        ViewData["Title"] = code == 404 ? "ページが見つかりません" : "エラー";
        ViewBag.StatusCode = code;
        return View("Status");
    }
}
