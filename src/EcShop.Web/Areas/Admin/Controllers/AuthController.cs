using System.Security.Claims;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>管理画面のログイン・ログアウト。</summary>
[Area("Admin")]
public class AuthController(AccountService accounts) : Controller
{
    /// <summary>ログイン画面。</summary>
    [HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        ViewData["Title"] = "管理画面ログイン";
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    /// <summary>ログインする。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string loginId, string password, string? returnUrl)
    {
        ViewData["Title"] = "管理画面ログイン";
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.LoginId = loginId;

        var result = await accounts.AuthenticateAdminAsync(loginId, password);
        if (!result.Succeeded)
        {
            ViewBag.Error = result.Error;
            return View();
        }

        var admin = result.Value!;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, admin.Id.ToString()),
            new(ClaimTypes.Name, admin.Name),
            new(AuthClaims.AdminRole, admin.Role.ToString()),
        };

        await HttpContext.SignInAsync(
            AuthSchemes.Admin,
            new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Admin)),
            new AuthenticationProperties { IsPersistent = false });

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
    }

    /// <summary>ログアウトする。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AuthSchemes.Admin);
        return RedirectToAction(nameof(Login));
    }
}
