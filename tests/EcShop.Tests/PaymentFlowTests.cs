using System.Text.Json;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using EcShop.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Tests;

/// <summary>
/// 決済代行会社との連携を、実際の SQL Server と疑似決済会社を通して検証する。
/// 与信・売上確定・取消・返金・入金通知までを、注文の流れと合わせて確認する。
/// </summary>
[Collection(DatabaseCollection.Name)]
public class PaymentFlowTests(DatabaseFixture fixture)
{
    /// <summary>承認されるテストカード。</summary>
    private static CardInput GoodCard => new("4242424242424242", 12, DateTime.Today.Year + 2, "123", "TARO YAMADA");

    /// <summary>カード会社に拒否されるテストカード。</summary>
    private static CardInput DeclinedCard => new("4000000000000002", 12, DateTime.Today.Year + 2, "123", "TARO YAMADA");

    /// <summary>3-D セキュア認証が必要なテストカード。</summary>
    private static CardInput ThreeDSecureCard => new("4000000000003220", 12, DateTime.Today.Year + 2, "123", "TARO YAMADA");

    private void RequireDatabase() => Assert.True(fixture.IsAvailable, fixture.SkipReason ?? "");

    // ---------------- カード決済 ----------------

    [Fact]
    public async Task カード決済の注文では与信が取得される()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (productId, customerId) = await ArrangeCartAsync(svc, "PAY-001", 5000m, 2);

        var result = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));

        Assert.True(result.Succeeded, result.Error);
        var order = result.Value!;

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions)
            .FirstAsync(p => p.OrderId == order.Id);

        Assert.Equal(PaymentStatus.Authorized, payment.Status);
        Assert.Equal(PaymentType.CardOnline, payment.Type);
        Assert.Equal(order.GrandTotal, payment.Amount);
        Assert.Equal("VISA", payment.CardBrand);
        Assert.Equal("4242", payment.CardLast4);
        Assert.StartsWith("pay_", payment.ProviderPaymentId!, StringComparison.Ordinal);
        Assert.NotNull(payment.AuthorizedAt);

        // 与信の時点では売上は立たない。
        Assert.Equal(0m, payment.CapturedAmount);
        Assert.Equal(OrderStatus.Pending, order.Status);

        // 決済代行会社とのやり取りが記録されている。
        var tx = Assert.Single(payment.Transactions);
        Assert.Equal(PaymentTransactionType.Authorize, tx.Type);
        Assert.True(tx.Succeeded);

        // 在庫は引き当てられている。
        Assert.Equal(8, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
    }

    [Fact]
    public async Task カード番号やセキュリティコードは保存されない()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-002", 3000m, 1);

        var result = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
        Assert.True(result.Succeeded, result.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == result.Value!.Id);

        // 決済レコードにも通信ログにも、カード番号とセキュリティコードは現れない。
        var everything = string.Join("|", new[]
            {
                payment.CardBrand, payment.CardLast4, payment.ProviderPaymentId,
            }.Concat(payment.Transactions.SelectMany(t => new[] { t.RequestJson, t.ResponseJson, t.Message })));

        Assert.DoesNotContain("4242424242424242", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("\"123\"", everything, StringComparison.Ordinal);

        // 疑似決済会社側の台帳にも残さない。
        var record = await verify.SandboxGatewayRecords.FirstAsync(r => r.PaymentId == payment.ProviderPaymentId);
        Assert.Equal("4242", record.CardLast4);
        Assert.DoesNotContain("4242424242424242", record.LastResponseJson ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task カードが拒否されると注文は成立せず在庫とかごが戻る()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (productId, customerId) = await ArrangeCartAsync(svc, "PAY-003", 4000m, 2);

        var result = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, DeclinedCard));

        Assert.False(result.Succeeded);
        Assert.Contains("承認されませんでした", result.Error!);

        using var verify = fixture.CreateContext();

        // 注文はキャンセル済みとして残り、在庫は元に戻る。
        var order = await verify.Orders.OrderByDescending(o => o.Id).FirstAsync(o => o.CustomerId == customerId);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(10, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());

        // 決済は失敗として記録され、理由が残る。
        var payment = await verify.Payments.FirstAsync(p => p.OrderId == order.Id);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal("card_declined", payment.FailureCode);

        // やり直せるよう、かごの中身は元に戻っている。
        Assert.Equal(2, await svc.Carts.GetItemCountAsync(new CartOwner(customerId, null)));
    }

    [Fact]
    public async Task 桁数や有効期限が不正なカードは決済代行会社に弾かれる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-004", 2000m, 1);

        var expired = new CardInput("4242424242424242", 1, DateTime.Today.Year - 1, "123", null);
        var result = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, expired));

        Assert.False(result.Succeeded);
        Assert.Contains("有効期限", result.Error!);
    }

    // ---------------- 3-D セキュア ----------------

    [Fact]
    public async Task 本人認証が必要なカードは認証待ちになる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-010", 6000m, 1);

        var result = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, ThreeDSecureCard));

        Assert.True(result.Succeeded, result.Error);
        var payment = result.Value!.Payment!;

        Assert.Equal(PaymentStatus.RequiresAction, payment.Status);
        Assert.True(payment.NeedsCustomerAction);
        Assert.StartsWith("/payments/3ds/", payment.ActionUrl!, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(payment.ActionToken));
    }

    [Fact]
    public async Task 本人認証に成功すると与信済みになる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-011", 6000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, ThreeDSecureCard));
        var token = placed.Value!.Payment!.ActionToken!;

        var confirmed = await svc.Payments.ConfirmThreeDSecureAsync(token, approved: true, "customer");

        Assert.True(confirmed.Succeeded, confirmed.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == placed.Value!.Id);
        Assert.Equal(PaymentStatus.Authorized, payment.Status);
        Assert.Null(payment.ActionToken);
        Assert.Contains(payment.Transactions, t => t.Type == PaymentTransactionType.ThreeDSecure && t.Succeeded);
    }

    [Fact]
    public async Task 本人認証に失敗すると決済が失敗し注文を取り消せる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (productId, customerId) = await ArrangeCartAsync(svc, "PAY-012", 6000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, ThreeDSecureCard));
        var orderId = placed.Value!.Id;
        var token = placed.Value.Payment!.ActionToken!;

        var confirmed = await svc.Payments.ConfirmThreeDSecureAsync(token, approved: false, "customer");
        Assert.False(confirmed.Succeeded);

        var abandoned = await svc.Checkout.AbandonForPaymentFailureAsync(
            orderId, customerId, "本人認証に失敗したため注文を取り消しました。");
        Assert.True(abandoned.Succeeded, abandoned.Error);

        using var verify = fixture.CreateContext();
        Assert.Equal(OrderStatus.Cancelled, await verify.Orders.Where(o => o.Id == orderId).Select(o => o.Status).FirstAsync());
        Assert.Equal(10, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
        Assert.Equal(1, await svc.Carts.GetItemCountAsync(new CartOwner(customerId, null)));
    }

    // ---------------- 売上確定・取消・返金 ----------------

    [Fact]
    public async Task 出荷にあわせて売上が確定する()
    {
        RequireDatabase();
        fixture.SetCaptureMode(PaymentCaptureMode.OnShipment);

        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-020", 5000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
        var orderId = placed.Value!.Id;

        Assert.True((await svc.Admin.ChangeOrderStatusAsync(orderId, OrderStatus.Paid, "admin", null, null, svc.Checkout)).Succeeded);
        Assert.True((await svc.Admin.ChangeOrderStatusAsync(orderId, OrderStatus.Preparing, "admin", null, null, svc.Checkout)).Succeeded);

        // 出荷済みへ進めた時点で売上が確定する。
        var shipped = await svc.Admin.ChangeOrderStatusAsync(orderId, OrderStatus.Shipped, "admin", null, "TRK-1", svc.Checkout);
        Assert.True(shipped.Succeeded, shipped.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == orderId);
        Assert.Equal(PaymentStatus.Captured, payment.Status);
        Assert.Equal(payment.Amount, payment.CapturedAmount);
        Assert.NotNull(payment.CapturedAt);
        Assert.Contains(payment.Transactions, t => t.Type == PaymentTransactionType.Capture && t.Succeeded);
    }

    [Fact]
    public async Task 即時売上の設定なら注文時に売上が確定し入金確認済みになる()
    {
        RequireDatabase();
        fixture.SetCaptureMode(PaymentCaptureMode.Immediate);
        try
        {
            using var svc = fixture.CreateAll();
            var (_, customerId) = await ArrangeCartAsync(svc, "PAY-021", 7000m, 1);

            var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
            Assert.True(placed.Succeeded, placed.Error);

            using var verify = fixture.CreateContext();
            var order = await verify.Orders.Include(o => o.Payment).FirstAsync(o => o.Id == placed.Value!.Id);

            Assert.Equal(PaymentStatus.Captured, order.Payment!.Status);
            Assert.Equal(order.GrandTotal, order.Payment.CapturedAmount);

            // 決済が完了しているので、注文も入金確認済みまで進む。
            Assert.Equal(OrderStatus.Paid, order.Status);
            Assert.NotNull(order.PaidAt);
        }
        finally
        {
            fixture.SetCaptureMode(PaymentCaptureMode.OnShipment);
        }
    }

    [Fact]
    public async Task 与信済みの注文をキャンセルすると与信が取り消される()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (productId, customerId) = await ArrangeCartAsync(svc, "PAY-030", 5000m, 2);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
        var orderId = placed.Value!.Id;

        var cancelled = await svc.Checkout.CancelByCustomerAsync(orderId, customerId, "お客様都合");
        Assert.True(cancelled.Succeeded, cancelled.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == orderId);

        Assert.Equal(PaymentStatus.Voided, payment.Status);
        Assert.NotNull(payment.VoidedAt);
        Assert.Contains(payment.Transactions, t => t.Type == PaymentTransactionType.Void && t.Succeeded);
        Assert.Equal(10, await verify.Products.Where(p => p.Id == productId).Select(p => p.StockQty).FirstAsync());
    }

    [Fact]
    public async Task 売上確定済みの注文をキャンセルすると全額返金される()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-031", 8000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
        var orderId = placed.Value!.Id;

        await svc.Admin.ChangeOrderStatusAsync(orderId, OrderStatus.Paid, "admin", null, null, svc.Checkout);
        await svc.Payments.CaptureAsync(orderId, "admin");

        var cancelled = await svc.Admin.ChangeOrderStatusAsync(
            orderId, OrderStatus.Cancelled, "admin", "在庫確保できず", null, svc.Checkout);
        Assert.True(cancelled.Succeeded, cancelled.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == orderId);

        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal(payment.CapturedAmount, payment.RefundedAmount);
        Assert.Contains(payment.Transactions, t => t.Type == PaymentTransactionType.Refund && t.Succeeded);
    }

    [Fact]
    public async Task 一部返金ができ返金可能額を超える返金は拒否される()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-032", 10000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCardId, GoodCard));
        var orderId = placed.Value!.Id;
        var total = placed.Value.GrandTotal;

        await svc.Payments.CaptureAsync(orderId, "admin");

        // 一部だけ返金する。
        Assert.True((await svc.Payments.RefundAsync(orderId, 1000m, "一部返品", "admin")).Succeeded);

        using (var verify = fixture.CreateContext())
        {
            var payment = await verify.Payments.FirstAsync(p => p.OrderId == orderId);
            Assert.Equal(PaymentStatus.PartiallyRefunded, payment.Status);
            Assert.Equal(1000m, payment.RefundedAmount);
            Assert.Equal(total - 1000m, payment.RefundableAmount);
        }

        // 残額を超える返金は拒否される。
        var tooMuch = await svc.Payments.RefundAsync(orderId, total, "過剰返金", "admin");
        Assert.False(tooMuch.Succeeded);
        Assert.Contains("返金可能額", tooMuch.Error!);

        // 残額ちょうどの返金で全額返金になる。
        Assert.True((await svc.Payments.RefundAsync(orderId, total - 1000m, "残額返金", "admin")).Succeeded);

        using var final = fixture.CreateContext();
        Assert.Equal(PaymentStatus.Refunded,
            await final.Payments.Where(p => p.OrderId == orderId).Select(p => p.Status).FirstAsync());
    }

    // ---------------- コンビニ払いと入金通知 ----------------

    [Fact]
    public async Task コンビニ払いは払込票が発行され入金待ちになる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-040", 3000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCvsId, card: null));
        Assert.True(placed.Succeeded, placed.Error);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == placed.Value!.Id);

        Assert.Equal(PaymentStatus.AwaitingPayment, payment.Status);
        Assert.False(string.IsNullOrEmpty(payment.PaymentSlipNo));
        Assert.False(string.IsNullOrEmpty(payment.PaymentSlipStore));
        Assert.NotNull(payment.ExpiresAt);
        Assert.Contains(payment.Transactions, t => t.Type == PaymentTransactionType.Issue && t.Succeeded);
        Assert.Equal(OrderStatus.Pending, placed.Value!.Status);
    }

    [Fact]
    public async Task 入金通知を受け取ると売上確定と入金確認済みになる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-041", 4000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCvsId, card: null));
        var orderId = placed.Value!.Id;
        var providerPaymentId = placed.Value.Payment!.ProviderPaymentId!;

        // 決済代行会社側で入金が発生し、通知が送られてくる。
        var (ok, _, payload) = await svc.Sandbox.SimulateSlipPaidAsync(providerPaymentId);
        Assert.True(ok);

        var signature = WebhookSignature.Compute(payload!, fixture.PaymentOptions.WebhookSecret);
        var handled = await svc.Payments.HandleWebhookAsync(SandboxPaymentProcessor.Provider, payload!, signature);
        Assert.True(handled.Succeeded, handled.Error);

        using var verify = fixture.CreateContext();
        var order = await verify.Orders.Include(o => o.Payment).FirstAsync(o => o.Id == orderId);

        Assert.Equal(PaymentStatus.Captured, order.Payment!.Status);
        Assert.Equal(order.Payment.Amount, order.Payment.CapturedAmount);
        Assert.Equal(OrderStatus.Paid, order.Status);

        var evt = await verify.PaymentWebhookEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.True(evt.SignatureValid);
        Assert.True(evt.Processed);
    }

    [Fact]
    public async Task 署名が一致しない通知は反映されない()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-042", 4000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCvsId, card: null));
        var orderId = placed.Value!.Id;
        var providerPaymentId = placed.Value.Payment!.ProviderPaymentId!;

        var (_, _, payload) = await svc.Sandbox.SimulateSlipPaidAsync(providerPaymentId);

        var handled = await svc.Payments.HandleWebhookAsync(
            SandboxPaymentProcessor.Provider, payload!, "0000000000000000000000000000000000000000000000000000000000000000");

        Assert.False(handled.Succeeded);
        Assert.Contains("署名", handled.Error!);

        using var verify = fixture.CreateContext();
        var order = await verify.Orders.Include(o => o.Payment).FirstAsync(o => o.Id == orderId);

        // 注文も決済も動かない。
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(PaymentStatus.AwaitingPayment, order.Payment!.Status);

        var evt = await verify.PaymentWebhookEvents.OrderByDescending(e => e.Id).FirstAsync();
        Assert.False(evt.SignatureValid);
        Assert.False(evt.Processed);
    }

    [Fact]
    public async Task 同じ通知が再送されても二重に処理しない()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-043", 4000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCvsId, card: null));
        var orderId = placed.Value!.Id;
        var providerPaymentId = placed.Value.Payment!.ProviderPaymentId!;

        var (_, _, payload) = await svc.Sandbox.SimulateSlipPaidAsync(providerPaymentId);
        var signature = WebhookSignature.Compute(payload!, fixture.PaymentOptions.WebhookSecret);

        Assert.True((await svc.Payments.HandleWebhookAsync(SandboxPaymentProcessor.Provider, payload!, signature)).Succeeded);
        Assert.True((await svc.Payments.HandleWebhookAsync(SandboxPaymentProcessor.Provider, payload!, signature)).Succeeded);

        using var verify = fixture.CreateContext();
        var payment = await verify.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == orderId);

        // 反映は 1 回だけ。売上が二重に立たない。
        Assert.Equal(payment.Amount, payment.CapturedAmount);
        Assert.Single(payment.Transactions, t => t.Type == PaymentTransactionType.Webhook);

        // 受信記録は通知 ID ごとに 1 件だけ。再送されたことは記録に残す。
        var eventId = JsonDocument.Parse(payload!).RootElement.GetProperty("id").GetString();
        var events = await verify.PaymentWebhookEvents.Where(e => e.EventId == eventId).ToListAsync();
        Assert.Single(events);
        Assert.Contains("読み飛ばし", events[0].Result!);
    }

    // ---------------- 決済代行会社を経由しない支払い ----------------

    [Fact]
    public async Task 代金引換はオンライン決済を行わず完了時に回収済みとなる()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-050", 3000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentCodId, card: null));
        var orderId = placed.Value!.Id;

        using (var verify = fixture.CreateContext())
        {
            var payment = await verify.Payments.FirstAsync(p => p.OrderId == orderId);
            Assert.Equal(PaymentStatus.NotRequired, payment.Status);
            Assert.Null(payment.ProviderCode);
            Assert.Null(payment.ProviderPaymentId);
        }

        foreach (var next in new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.Completed })
        {
            var moved = await svc.Admin.ChangeOrderStatusAsync(orderId, next, "admin", null, "TRK-2", svc.Checkout);
            Assert.True(moved.Succeeded, moved.Error);
        }

        using var final = fixture.CreateContext();
        var settled = await final.Payments.FirstAsync(p => p.OrderId == orderId);
        Assert.Equal(PaymentStatus.Captured, settled.Status);
        Assert.Equal(settled.Amount, settled.CapturedAmount);
    }

    [Fact]
    public async Task 銀行振込は入金確認の操作で売上確定として記録される()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-051", 3000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentBankId, card: null));
        var orderId = placed.Value!.Id;

        using (var verify = fixture.CreateContext())
        {
            Assert.Equal(PaymentStatus.AwaitingPayment,
                await verify.Payments.Where(p => p.OrderId == orderId).Select(p => p.Status).FirstAsync());
        }

        Assert.True((await svc.Admin.ChangeOrderStatusAsync(orderId, OrderStatus.Paid, "admin", null, null, svc.Checkout)).Succeeded);

        using var final = fixture.CreateContext();
        var payment = await final.Payments.Include(p => p.Transactions).FirstAsync(p => p.OrderId == orderId);
        Assert.Equal(PaymentStatus.Captured, payment.Status);
        Assert.Contains(payment.Transactions, t => t.ResultCode == "offline_paid");
    }

    // ---------------- 冪等性 ----------------

    [Fact]
    public async Task 同じ冪等キーの与信要求は決済が二重に作られない()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();

        var request = new GatewayAuthorizeRequest
        {
            OrderNo = "IDEMP-" + Guid.NewGuid().ToString("N")[..8],
            Amount = 5000m,
            Card = GoodCard,
            IdempotencyKey = "idem-" + Guid.NewGuid().ToString("N"),
        };

        var first = await svc.Sandbox.AuthorizeAsync(request);
        var second = await svc.Sandbox.AuthorizeAsync(request);

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);

        // 2 回目は 1 回目と同じ決済 ID が返り、台帳にも 1 件しか作られない。
        Assert.Equal(first.ProviderPaymentId, second.ProviderPaymentId);

        using var verify = fixture.CreateContext();
        var count = await verify.SandboxGatewayRecords.CountAsync(r => r.MerchantOrderNo == request.OrderNo);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task 与信されていない決済は売上確定できない()
    {
        RequireDatabase();
        using var svc = fixture.CreateAll();
        var (_, customerId) = await ArrangeCartAsync(svc, "PAY-060", 3000m, 1);

        var placed = await svc.Checkout.PlaceOrderAsync(Request(customerId, fixture.PaymentBankId, card: null));

        var result = await svc.Payments.CaptureAsync(placed.Value!.Id, "admin");

        Assert.False(result.Succeeded);
        Assert.Contains("確定できる状態ではありません", result.Error!);
    }

    // ---------------- 補助 ----------------

    /// <summary>商品と会員を用意し、かごへ入れる。</summary>
    private async Task<(int ProductId, int CustomerId)> ArrangeCartAsync(
        DatabaseFixture.TestServices svc, string code, decimal price, int qty)
    {
        var productId = fixture.AddProduct($"{code}-{Guid.NewGuid().ToString("N")[..6]}", price, 10);
        var customerId = fixture.AddCustomer($"pay{Guid.NewGuid():N}@example.com");

        var added = await svc.Carts.AddAsync(new CartOwner(customerId, null), productId, qty);
        Assert.True(added.Succeeded, added.Error);

        return (productId, customerId);
    }

    private PlaceOrderRequest Request(int customerId, int paymentMethodId, CardInput? card) => new()
    {
        CustomerId = customerId,
        ShippingMethodId = fixture.ShippingNormalId,
        PaymentMethodId = paymentMethodId,
        ShipToName = "テスト太郎",
        ShipToPostalCode = "1000005",
        ShipToPrefecture = "東京都",
        ShipToCity = "千代田区",
        ShipToAddress1 = "丸の内1-1-1",
        Card = card,
    };
}
