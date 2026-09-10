using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>管理画面のトップ（サマリ）。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class DashboardController(AdminService admin) : Controller
{
    /// <summary>ダッシュボード。</summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "ダッシュボード";
        return View(await admin.GetDashboardAsync());
    }
}
