using System.Security.Claims;
using EcShop.Core.Data;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Web.Controllers;

/// <summary>
/// 購入者から見える決済関連の画面と、決済代行会社からの通知の受け口。
/// </summary>
[Route("payments")]
public class PaymentsController(
    PaymentService payments,
    CheckoutService checkout,
    EcShopDbContext db,
    ILogger<PaymentsController> logger) : Controller
{
    /// <summary>
    /// 3-D セキュアの本人認証画面。
    /// 本番環境ではカード会社のページへ遷移する部分にあたる。
    /// </summary>
    [HttpGet("3ds/{token}")]
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> ThreeDSecure(string token)
    {
        var customerId = User.GetCustomerId()!.Value;

        var payment = await db.Payments.AsNoTracking().Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.ActionToken == token && p.Order!.CustomerId == customerId);
        if (payment is null)
        {
            TempData["Error"] = "認証情報が見つかりません。もう一度お手続きください。";
            return RedirectToAction("Index", "Cart");
        }

        ViewData["Title"] = "本人認証（3-D セキュア）";
        ViewBag.Token = token;
        ViewBag.Payment = payment;
        return View();
    }

    /// <summary>本人認証の結果を送信する。</summary>
    [HttpPost("3ds/{token}"), ValidateAntiForgeryToken]
    [Authorize(Policy = AuthPolicies.Customer)]
    public async Task<IActionResult> ThreeDSecure(string token, bool approved)
    {
        var customerId = User.GetCustomerId()!.Value;

        var payment = await db.Payments.AsNoTracking().Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.ActionToken == token && p.Order!.CustomerId == customerId);
        if (payment is null)
        {
            TempData["Error"] = "認証情報が見つかりません。もう一度お手続きください。";
            return RedirectToAction("Index", "Cart");
        }

        var orderId = payment.OrderId;
        var result = await payments.ConfirmThreeDSecureAsync(
            token, approved, User.FindFirstValue(System.Security.Claims.ClaimTypes.Email) ?? "customer");

        if (!result.Succeeded)
        {
            // 認証に失敗した注文は成立させず、在庫とポイントを戻したうえで、かごを元に戻す。
            var cancel = await checkout.AbandonForPaymentFailureAsync(
                orderId, customerId, "本人認証に失敗したため注文を取り消しました。");

            TempData["Error"] = cancel.Succeeded
                ? $"{result.Error} ご注文は取り消しました。カートの内容はそのまま残しています。"
                : result.Error;
            return RedirectToAction("Index", "Cart");
        }

        TempData["Success"] = "本人認証が完了しました。ご注文を受け付けました。";
        return RedirectToAction("Complete", "Checkout", new { id = orderId });
    }

    /// <summary>
    /// 決済代行会社からの通知（Webhook）の受け口。
    /// 署名を検証し、正しい通知だけを反映する。同じ通知が再送されても二重処理しない。
    /// </summary>
    [HttpPost("webhook/{provider}")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Webhook(string provider, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(ct);

        var signature = Request.Headers[WebhookSignatureHeader].ToString();
        var result = await payments.HandleWebhookAsync(provider, payload, signature, ct);

        if (!result.Succeeded)
        {
            logger.LogWarning("決済通知を受け付けませんでした。provider={Provider} reason={Reason}", provider, result.Error);
            // 署名不正は 400、それ以外の未処理は 422 として決済代行会社へ返す。
            return result.Error == "署名が一致しません。"
                ? BadRequest(new { received = false, message = result.Error })
                : UnprocessableEntity(new { received = false, message = result.Error });
        }

        return Ok(new { received = true });
    }

    /// <summary>署名を載せるヘッダー名。</summary>
    private const string WebhookSignatureHeader = EcShop.Core.Payments.WebhookSignature.HeaderName;
}
