using System.Text;
using EcShop.Core.Common;
using EcShop.Core.Enums;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>受注の照会とステータス管理。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class OrdersController(AdminService admin, CheckoutService checkout) : Controller
{
    /// <summary>受注一覧。</summary>
    public async Task<IActionResult> Index(string? keyword, OrderStatus? status, DateTime? from, DateTime? to, int page = 1)
    {
        ViewData["Title"] = "受注一覧";
        ViewBag.Keyword = keyword;
        ViewBag.Status = status;
        ViewBag.From = from;
        ViewBag.To = to;

        return View(await admin.SearchOrdersAsync(keyword, status, from, to, Math.Max(1, page), 20));
    }

    /// <summary>受注の詳細。</summary>
    public async Task<IActionResult> Details(int id)
    {
        var order = await admin.GetOrderAsync(id);
        if (order is null) return NotFound();

        ViewData["Title"] = $"受注詳細 {order.OrderNo}";
        return View(order);
    }

    /// <summary>ステータスを変更する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStatus(int id, OrderStatus to, string? note, string? trackingNo)
    {
        var result = await admin.ChangeOrderStatusAsync(id, to, User.Identity?.Name ?? "admin", note, trackingNo, checkout);
        if (result.Succeeded) TempData["Success"] = $"ステータスを「{OrderWorkflow.DisplayName(to)}」に変更しました。";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>管理メモを保存する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Note(int id, string? adminNote)
    {
        var result = await admin.SaveAdminNoteAsync(id, adminNote);
        if (result.Succeeded) TempData["Success"] = "管理メモを保存しました。";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>受注データを CSV で書き出す。</summary>
    public async Task<IActionResult> ExportCsv(DateTime? from, DateTime? to)
    {
        var start = from ?? DateTime.Today.AddMonths(-1);
        var end = to ?? DateTime.Today;
        var csv = await admin.ExportOrdersCsvAsync(start, end);

        // Excel で開いたときに文字化けしないよう UTF-8 BOM を付ける。
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
        var fileName = $"orders_{start:yyyyMMdd}_{end:yyyyMMdd}.csv";
        return File(bytes, "text/csv", fileName);
    }
}
