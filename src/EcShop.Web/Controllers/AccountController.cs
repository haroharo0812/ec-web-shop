using System.Security.Claims;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>会員のログイン・登録・マイページ。</summary>
public class AccountController(
    AccountService accounts,
    CartService carts,
    CheckoutService checkout,
    CartCookieAccessor cartCookie,
    EcShopDbContext db) : Controller
{
    /// <summary>ログイン画面。</summary>
    [HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        ViewData["Title"] = "ログイン";
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    /// <summary>ログインする。未ログイン時のかごは会員のかごへ引き継ぐ。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        ViewData["Title"] = "ログイン";
        if (!ModelState.IsValid) return View(model);

        var result = await accounts.AuthenticateAsync(model.Email, model.Password);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        var customer = result.Value!;
        var guestKey = cartCookie.GetGuestKey();

        await SignInCustomerAsync(customer);
        await carts.MergeGuestCartAsync(guestKey, customer.Id);
        cartCookie.ClearGuestKey();

        TempData["Success"] = $"{customer.Name} さん、ようこそ。";

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>ログアウトする。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AuthSchemes.Customer);
        TempData["Info"] = "ログアウトしました。";
        return RedirectToAction("Index", "Home");
    }

    /// <summary>会員登録画面。</summary>
    [HttpGet]
    public IActionResult Register()
    {
        ViewData["Title"] = "会員登録";
        return View(new RegisterViewModel());
    }

    /// <summary>会員登録する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        ViewData["Title"] = "会員登録";
        if (!ModelState.IsValid) return View(model);

        var result = await accounts.RegisterAsync(new RegisterRequest
        {
            Email = model.Email,
            Password = model.Password,
            Name = model.Name,
            NameKana = model.NameKana,
            Phone = model.Phone,
            PostalCode = model.PostalCode,
            Prefecture = model.Prefecture,
            City = model.City,
            Address1 = model.Address1,
            Address2 = model.Address2,
        });

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        var customer = result.Value!;
        var guestKey = cartCookie.GetGuestKey();
        await SignInCustomerAsync(customer);
        await carts.MergeGuestCartAsync(guestKey, customer.Id);
        cartCookie.ClearGuestKey();

        TempData["Success"] = customer.PointBalance > 0
            ? $"会員登録が完了しました。ご登録特典として {customer.PointBalance:N0} ポイントを進呈しました。"
            : "会員登録が完了しました。";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>マイページのトップ。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Index()
    {
        var customerId = User.GetCustomerId()!.Value;
        var customer = await accounts.GetAsync(customerId);
        if (customer is null) return NotFound();

        var salesStatuses = new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed };

        ViewData["Title"] = "マイページ";
        return View(new MyPageViewModel
        {
            Customer = customer,
            RecentOrders = await db.Orders.AsNoTracking().Include(o => o.Items)
                .Where(o => o.CustomerId == customerId)
                .OrderByDescending(o => o.OrderedAt).Take(5).ToListAsync(),
            FavoriteCount = await db.Favorites.CountAsync(f => f.CustomerId == customerId),
            AddressCount = await db.CustomerAddresses.CountAsync(a => a.CustomerId == customerId),
            OrderCount = await db.Orders.CountAsync(o => o.CustomerId == customerId),
            LifetimeAmount = await db.Orders
                .Where(o => o.CustomerId == customerId && salesStatuses.Contains(o.Status))
                .SumAsync(o => (decimal?)o.GrandTotal) ?? 0m,
        });
    }

    /// <summary>会員情報の編集。</summary>
    [HttpGet, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Profile()
    {
        var customer = await accounts.GetAsync(User.GetCustomerId()!.Value);
        if (customer is null) return NotFound();

        ViewData["Title"] = "会員情報の変更";
        return View(new RegisterViewModel
        {
            Email = customer.Email,
            Name = customer.Name,
            NameKana = customer.NameKana,
            Phone = customer.Phone,
            PostalCode = customer.PostalCode,
            Prefecture = customer.Prefecture,
            City = customer.City,
            Address1 = customer.Address1,
            Address2 = customer.Address2,
            AgreeTerms = true,
        });
    }

    /// <summary>会員情報を保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Profile(RegisterViewModel model)
    {
        ViewData["Title"] = "会員情報の変更";

        // 会員情報の更新ではパスワードとメールアドレスは扱わないため検証対象から外す。
        ModelState.Remove(nameof(RegisterViewModel.Password));
        ModelState.Remove(nameof(RegisterViewModel.PasswordConfirm));
        ModelState.Remove(nameof(RegisterViewModel.Email));
        ModelState.Remove(nameof(RegisterViewModel.AgreeTerms));

        if (!ModelState.IsValid) return View(model);

        var result = await accounts.UpdateProfileAsync(User.GetCustomerId()!.Value, new RegisterRequest
        {
            Name = model.Name,
            NameKana = model.NameKana,
            Phone = model.Phone,
            PostalCode = model.PostalCode,
            Prefecture = model.Prefecture,
            City = model.City,
            Address1 = model.Address1,
            Address2 = model.Address2,
        });

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = "会員情報を更新しました。";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>パスワード変更画面。</summary>
    [HttpGet, Authorize(Policy = AuthPolicies.Customer)]
    public IActionResult Password()
    {
        ViewData["Title"] = "パスワードの変更";
        return View(new ChangePasswordViewModel());
    }

    /// <summary>パスワードを変更する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Password(ChangePasswordViewModel model)
    {
        ViewData["Title"] = "パスワードの変更";
        if (!ModelState.IsValid) return View(model);

        var result = await accounts.ChangePasswordAsync(
            User.GetCustomerId()!.Value, model.CurrentPassword, model.NewPassword);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = "パスワードを変更しました。";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>お届け先の一覧。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Addresses()
    {
        ViewData["Title"] = "お届け先の管理";
        return View(await accounts.GetAddressesAsync(User.GetCustomerId()!.Value));
    }

    /// <summary>お届け先の編集画面。</summary>
    [HttpGet, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> AddressEdit(int? id)
    {
        var customerId = User.GetCustomerId()!.Value;
        var model = new CustomerAddress { CustomerId = customerId, Label = "自宅" };

        if (id is { } addressId)
        {
            var found = (await accounts.GetAddressesAsync(customerId)).FirstOrDefault(a => a.Id == addressId);
            if (found is null) return NotFound();
            model = found;
        }

        ViewData["Title"] = id is null ? "お届け先の追加" : "お届け先の編集";
        return View(model);
    }

    /// <summary>お届け先を保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> AddressEdit(CustomerAddress model)
    {
        ViewData["Title"] = model.Id == 0 ? "お届け先の追加" : "お届け先の編集";
        ModelState.Remove(nameof(CustomerAddress.Customer));
        if (!ModelState.IsValid) return View(model);

        var result = await accounts.SaveAddressAsync(User.GetCustomerId()!.Value, model);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = "お届け先を保存しました。";
        return RedirectToAction(nameof(Addresses));
    }

    /// <summary>お届け先を削除する。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> AddressDelete(int id)
    {
        var result = await accounts.DeleteAddressAsync(User.GetCustomerId()!.Value, id);
        if (result.Succeeded) TempData["Success"] = "お届け先を削除しました。";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Addresses));
    }

    /// <summary>注文履歴。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Orders(int page = 1)
    {
        ViewData["Title"] = "注文履歴";
        return View(await checkout.GetOrdersAsync(User.GetCustomerId()!.Value, Math.Max(1, page), 10));
    }

    /// <summary>注文の詳細。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> OrderDetail(int id)
    {
        var order = await checkout.GetOrderAsync(id, User.GetCustomerId()!.Value);
        if (order is null) return NotFound();

        ViewData["Title"] = $"注文詳細 {order.OrderNo}";
        return View(order);
    }

    /// <summary>注文をキャンセルする。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> CancelOrder(int id, string? reason)
    {
        var result = await checkout.CancelByCustomerAsync(
            id, User.GetCustomerId()!.Value, string.IsNullOrWhiteSpace(reason) ? "お客様都合によるキャンセル" : reason);

        if (result.Succeeded) TempData["Success"] = "ご注文をキャンセルしました。";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(OrderDetail), new { id });
    }

    /// <summary>お気に入り一覧。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Favorites()
    {
        ViewData["Title"] = "お気に入り";
        return View(await accounts.GetFavoritesAsync(User.GetCustomerId()!.Value));
    }

    /// <summary>お気に入りの登録・解除。</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> ToggleFavorite(int productId, string? returnUrl)
    {
        var added = await accounts.ToggleFavoriteAsync(User.GetCustomerId()!.Value, productId);
        TempData["Success"] = added ? "お気に入りに追加しました。" : "お気に入りから削除しました。";

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction("Details", "Products", new { id = productId });
    }

    /// <summary>ポイント履歴。</summary>
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> Points()
    {
        var customerId = User.GetCustomerId()!.Value;
        ViewData["Title"] = "ポイント履歴";
        ViewBag.Balance = (await accounts.GetAsync(customerId))?.PointBalance ?? 0;
        return View(await accounts.GetPointHistoryAsync(customerId, 100));
    }

    private async Task SignInCustomerAsync(Customer customer)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, customer.Id.ToString()),
            new(ClaimTypes.Name, customer.Name),
            new(ClaimTypes.Email, customer.Email),
        };

        var identity = new ClaimsIdentity(claims, AuthSchemes.Customer);
        await HttpContext.SignInAsync(
            AuthSchemes.Customer,
            new System.Security.Claims.ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }
}
