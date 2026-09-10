using EcShop.Core.Enums;
using EcShop.Core.Payments;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using EcShop.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcShop.Web.Controllers;

/// <summary>注文手続き（入力 → 確認 → 確定 → 完了）。</summary>
[Authorize(Policy = AuthPolicies.Customer)]
public class CheckoutController(
    CheckoutService checkout,
    AccountService accounts,
    CartCookieAccessor cartCookie) : Controller
{
    /// <summary>お届け先・配送方法・支払方法の入力画面。</summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var customerId = User.GetCustomerId()!.Value;

        // 既定のお届け先と、先頭の配送方法・支払方法をあらかじめ選んだ状態で試算する。
        var form = new CheckoutForm();
        var addresses = await accounts.GetAddressesAsync(customerId);
        var defaultAddress = addresses.FirstOrDefault(a => a.IsDefault) ?? addresses.FirstOrDefault();
        if (defaultAddress is not null)
        {
            form.AddressId = defaultAddress.Id;
            ApplyAddress(form, defaultAddress);
        }
        else
        {
            var customer = await accounts.GetAsync(customerId);
            if (customer is not null)
            {
                form.ShipToName = customer.Name;
                form.ShipToPhone = customer.Phone;
                form.ShipToPostalCode = customer.PostalCode ?? "";
                form.ShipToPrefecture = customer.Prefecture ?? "";
                form.ShipToCity = customer.City ?? "";
                form.ShipToAddress1 = customer.Address1 ?? "";
                form.ShipToAddress2 = customer.Address2;
            }
        }
        form.ShippingMethodId = (await checkout.GetShippingMethodsAsync()).FirstOrDefault()?.Id ?? 0;
        form.PaymentMethodId = (await checkout.GetPaymentMethodsAsync()).FirstOrDefault()?.Id ?? 0;

        var model = await BuildAsync(customerId, form, isConfirm: false);

        if (model.Quote.IsEmpty)
        {
            TempData["Info"] = "カートに商品がありません。";
            return RedirectToAction("Index", "Cart");
        }

        ViewData["Title"] = "注文手続き";
        return View(model);
    }

    /// <summary>
    /// 入力中の条件（配送方法・支払方法・クーポン・ポイント）で金額を再計算し、入力画面を出し直す。
    /// 確認画面へは進まないので、入力途中でも金額の変化を確かめられる。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Recalculate(CheckoutForm form)
    {
        var customerId = User.GetCustomerId()!.Value;

        if (form.AddressId > 0)
        {
            var address = (await accounts.GetAddressesAsync(customerId)).FirstOrDefault(a => a.Id == form.AddressId);
            if (address is not null) ApplyAddress(form, address);
        }

        // 入力途中の状態なので、必須項目の未入力を赤字で指摘しない。
        ModelState.Clear();

        var model = await BuildAsync(customerId, form, isConfirm: false);
        if (model.Quote.IsEmpty)
        {
            TempData["Info"] = "カートに商品がありません。";
            return RedirectToAction("Index", "Cart");
        }

        ViewData["Title"] = "注文手続き";
        return View(nameof(Index), model);
    }

    /// <summary>入力内容を再計算して確認画面を表示する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(CheckoutForm form)
    {
        var customerId = User.GetCustomerId()!.Value;

        // 住所帳から選ばれている場合は、その住所を正としてフォームへ反映する。
        if (form.AddressId > 0)
        {
            var address = (await accounts.GetAddressesAsync(customerId)).FirstOrDefault(a => a.Id == form.AddressId);
            if (address is not null)
            {
                ApplyAddress(form, address);
                ModelState.Clear();
                TryValidateModel(form);
            }
        }

        var model = await BuildAsync(customerId, form, isConfirm: true);

        if (model.Quote.IsEmpty)
        {
            TempData["Info"] = "カートに商品がありません。";
            return RedirectToAction("Index", "Cart");
        }

        if (!ModelState.IsValid || model.Quote.Warnings.Count > 0 || model.Quote.CouponError is not null)
        {
            ViewData["Title"] = "注文手続き";
            return View(nameof(Index), await BuildAsync(customerId, form, isConfirm: false));
        }

        ViewData["Title"] = "ご注文内容の確認";
        return View(model);
    }

    /// <summary>注文を確定する。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Place(CheckoutForm form)
    {
        var customerId = User.GetCustomerId()!.Value;

        // オンラインカード決済のときは、確認画面で入力されたカード情報を検査する。
        CardInput? card = null;
        var method = (await checkout.GetPaymentMethodsAsync())
            .FirstOrDefault(m => m.Id == form.PaymentMethodId);

        if (method?.RequiresCardInput == true)
        {
            var cardError = ValidateCard(form);
            if (cardError is not null)
            {
                ModelState.AddModelError(string.Empty, cardError);
                ViewData["Title"] = "ご注文内容の確認";
                return View(nameof(Confirm), await BuildAsync(customerId, form, isConfirm: true));
            }

            card = new CardInput(
                form.CardNumber!.Trim(),
                form.CardExpiryMonth!.Value,
                form.CardExpiryYear!.Value,
                form.CardSecurityCode!.Trim(),
                form.CardHolderName?.Trim());
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "注文手続き";
            return View(nameof(Index), await BuildAsync(customerId, form, isConfirm: false));
        }

        var result = await checkout.PlaceOrderAsync(new PlaceOrderRequest
        {
            Card = card,
            ReturnUrl = Url.Action(nameof(Complete), "Checkout", null, Request.Scheme),
            CustomerId = customerId,
            ShippingMethodId = form.ShippingMethodId,
            PaymentMethodId = form.PaymentMethodId,
            ShipToName = form.ShipToName,
            ShipToPhone = form.ShipToPhone,
            ShipToPostalCode = form.ShipToPostalCode,
            ShipToPrefecture = form.ShipToPrefecture,
            ShipToCity = form.ShipToCity,
            ShipToAddress1 = form.ShipToAddress1,
            ShipToAddress2 = form.ShipToAddress2,
            DesiredDeliveryDate = form.DesiredDeliveryDate,
            CouponCode = form.CouponCode,
            PointsUsed = form.PointsUsed,
            CustomerNote = form.CustomerNote,
        });

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            ViewData["Title"] = "注文手続き";
            return View(nameof(Index), await BuildAsync(customerId, form, isConfirm: false));
        }

        var order = result.Value!;

        // 3-D セキュアが必要な場合は、カード会社の認証画面へ遷移させる。
        if (order.Payment?.NeedsCustomerAction == true)
            return Redirect(order.Payment.ActionUrl!);

        return RedirectToAction(nameof(Complete), new { id = order.Id });
    }

    /// <summary>カード情報の入力内容を検査する。カード番号そのものはここでも保存しない。</summary>
    private static string? ValidateCard(CheckoutForm form)
    {
        if (string.IsNullOrWhiteSpace(form.CardNumber)) return "カード番号を入力してください。";
        if (form.CardExpiryMonth is null or < 1 or > 12) return "有効期限（月）を選択してください。";
        if (form.CardExpiryYear is null or < 2000) return "有効期限（年）を選択してください。";
        if (string.IsNullOrWhiteSpace(form.CardSecurityCode)) return "セキュリティコードを入力してください。";

        var digits = new string(form.CardNumber.Where(char.IsDigit).ToArray());
        if (digits.Length is < 12 or > 19) return "カード番号の桁数が正しくありません。";

        return null;
    }

    /// <summary>注文完了画面。</summary>
    [HttpGet]
    public async Task<IActionResult> Complete(int id)
    {
        var customerId = User.GetCustomerId()!.Value;
        var order = await checkout.GetOrderAsync(id, customerId);
        if (order is null) return NotFound();

        ViewData["Title"] = "ご注文ありがとうございました";
        return View(order);
    }

    private async Task<CheckoutViewModel> BuildAsync(int customerId, CheckoutForm form, bool isConfirm)
    {
        var owner = cartCookie.GetOwner(createIfMissing: false);
        var quote = await checkout.BuildQuoteAsync(owner, new QuoteOptions
        {
            ShippingMethodId = form.ShippingMethodId > 0 ? form.ShippingMethodId : null,
            PaymentMethodId = form.PaymentMethodId > 0 ? form.PaymentMethodId : null,
            CouponCode = form.CouponCode,
            PointsUsed = form.PointsUsed,
        });

        var customer = await accounts.GetAsync(customerId);

        return new CheckoutViewModel
        {
            Quote = quote,
            Addresses = await accounts.GetAddressesAsync(customerId),
            ShippingMethods = await checkout.GetShippingMethodsAsync(),
            PaymentMethods = await checkout.GetPaymentMethodsAsync(),
            Form = form,
            PointBalance = customer?.PointBalance ?? 0,
            IsConfirm = isConfirm,
        };
    }

    private static void ApplyAddress(CheckoutForm form, EcShop.Core.Entities.CustomerAddress a)
    {
        form.ShipToName = a.RecipientName;
        form.ShipToPhone = a.Phone;
        form.ShipToPostalCode = a.PostalCode;
        form.ShipToPrefecture = a.Prefecture;
        form.ShipToCity = a.City;
        form.ShipToAddress1 = a.Address1;
        form.ShipToAddress2 = a.Address2;
    }
}
