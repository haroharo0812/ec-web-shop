using System.Text;
using EcShop.Core.Data;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Areas.Admin.Controllers;

/// <summary>決済の照会と、売上確定・与信取消・返金の操作。</summary>
[Area("Admin"), Authorize(Policy = AuthPolicies.Admin)]
public class PaymentsController(
    PaymentService payments,
    SandboxPaymentProcessor sandbox,
    PaymentOptions options,
    EcShopDbContext db,
    IHttpClientFactory httpClientFactory) : Controller
{
    /// <summary>決済一覧。</summary>
    public async Task<IActionResult> Index(string? keyword, PaymentStatus? status, PaymentType? type, int page = 1)
    {
        ViewData["Title"] = "決済一覧";
        ViewBag.Keyword = keyword;
        ViewBag.Status = status;
        ViewBag.Type = type;
        ViewBag.GatewayName = payments.GatewayDisplayName;
        ViewBag.CaptureMode = await payments.GetCaptureModeAsync();
        ViewBag.Transport = options.Transport;

        return View(await payments.SearchAsync(keyword, status, type, Math.Max(1, page), 20));
    }

    /// <summary>決済代行会社から受信した通知の一覧。</summary>
    public async Task<IActionResult> Webhooks()
    {
        ViewData["Title"] = "決済通知（Webhook）";
        ViewBag.Endpoint = $"{Request.Scheme}://{Request.Host}/payments/webhook/{SandboxPaymentProcessor.Provider}";
        ViewBag.SignatureHeader = WebhookSignature.HeaderName;
        return View(await payments.GetWebhookEventsAsync(100));
    }

    /// <summary>売上を確定する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Capture(int orderId)
    {
        var result = await payments.CaptureAsync(orderId, Actor);
        SetMessage(result.Succeeded, result.Error, "売上を確定しました。");
        return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
    }

    /// <summary>与信を取り消す。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Void(int orderId)
    {
        var result = await payments.VoidAsync(orderId, Actor);
        SetMessage(result.Succeeded, result.Error, "与信を取り消しました。");
        return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
    }

    /// <summary>返金する。金額を指定すると一部返金になる。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Refund(int orderId, decimal amount, string? reason)
    {
        var result = await payments.RefundAsync(orderId, amount, reason, Actor);
        SetMessage(result.Succeeded, result.Error, $"{amount:N0} 円を返金しました。");
        return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
    }

    /// <summary>
    /// コンビニ払いの入金を疑似的に発生させ、決済代行会社からの通知を本システムへ送る。
    /// 本番環境では購入者がコンビニで支払った時点で同じ通知が届く。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SimulateSlipPaid(int orderId, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.OrderId == orderId, ct);
        if (payment?.ProviderPaymentId is null)
        {
            TempData["Error"] = "決済代行会社の決済 ID が見つかりません。";
            return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
        }

        var (ok, message, payload) = await sandbox.SimulateSlipPaidAsync(payment.ProviderPaymentId, ct);
        if (!ok || payload is null)
        {
            TempData["Error"] = message;
            return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
        }

        // 決済代行会社と同じ経路（HTTP ＋ 署名）で通知を送り、受信処理まで実際に通す。
        var endpoint = $"{Request.Scheme}://{Request.Host}/payments/webhook/{SandboxPaymentProcessor.Provider}";
        using var client = httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        content.Headers.Add(WebhookSignature.HeaderName, WebhookSignature.Compute(payload, options.WebhookSecret));

        try
        {
            using var response = await client.PostAsync(endpoint, content, ct);
            TempData[response.IsSuccessStatusCode ? "Success" : "Error"] = response.IsSuccessStatusCode
                ? "入金通知を送信し、注文へ反映しました。"
                : $"入金通知の送信に失敗しました（HTTP {(int)response.StatusCode}）。";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            TempData["Error"] = "入金通知の送信に失敗しました。アプリの URL を確認してください。";
        }

        return RedirectToAction("Details", "Orders", new { area = "Admin", id = orderId });
    }

    private string Actor => User.Identity?.Name ?? "admin";

    private void SetMessage(bool succeeded, string? error, string success)
    {
        if (succeeded) TempData["Success"] = success;
        else TempData["Error"] = error;
    }
}
