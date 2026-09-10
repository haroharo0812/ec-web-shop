using EcShop.Core.Data;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>買い物かご。</summary>
public class CartController(
    CartService carts,
    CheckoutService checkout,
    CartCookieAccessor cartCookie,
    EcShopDbContext db) : Controller
{
    /// <summary>かごの中身を表示する。</summary>
    public async Task<IActionResult> Index(string? couponCode)
    {
        ViewData["Title"] = "買い物かご";

        var owner = cartCookie.GetOwner(createIfMissing: false);
        var defaultShipping = await db.ShippingMethods.AsNoTracking()
            .Where(s => s.IsActive).OrderBy(s => s.SortOrder).FirstOrDefaultAsync();

        var quote = await checkout.BuildQuoteAsync(owner, new QuoteOptions
        {
            ShippingMethodId = defaultShipping?.Id,
            CouponCode = couponCode,
        });

        return View(new CartViewModel
        {
            Quote = quote,
            IsLoggedIn = User.GetCustomerId() is not null,
            DefaultShipping = defaultShipping,
        });
    }

    /// <summary>商品をかごに入れる。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, int quantity = 1, string? returnUrl = null)
    {
        var owner = cartCookie.GetOwner();
        var result = await carts.AddAsync(owner, productId, quantity);

        if (result.Succeeded) TempData["Success"] = "カートに追加しました。";
        else TempData["Error"] = result.Error;

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>数量を変更する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int cartItemId, int quantity)
    {
        var owner = cartCookie.GetOwner(createIfMissing: false);
        var result = await carts.UpdateQuantityAsync(owner, cartItemId, quantity);
        if (!result.Succeeded) TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>明細を削除する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int cartItemId)
    {
        var owner = cartCookie.GetOwner(createIfMissing: false);
        var result = await carts.RemoveAsync(owner, cartItemId);
        if (result.Succeeded) TempData["Success"] = "商品をカートから削除しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>かごを空にする。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear()
    {
        await carts.ClearAsync(cartCookie.GetOwner(createIfMissing: false));
        TempData["Success"] = "カートを空にしました。";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>クーポンコードを試算に反映する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ApplyCoupon(string? couponCode)
        => RedirectToAction(nameof(Index), new { couponCode });
}
