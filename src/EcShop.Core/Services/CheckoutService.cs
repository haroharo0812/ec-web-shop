using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Payments;
using EcShop.Core.Pricing;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>見積り（カート・注文確認画面）の入力条件。</summary>
public sealed class QuoteOptions
{
    /// <summary>配送方法 ID。未選択なら送料 0 で試算する。</summary>
    public int? ShippingMethodId { get; init; }
    /// <summary>支払方法 ID。</summary>
    public int? PaymentMethodId { get; init; }
    /// <summary>入力されたクーポンコード。</summary>
    public string? CouponCode { get; init; }
    /// <summary>利用希望ポイント。</summary>
    public int PointsUsed { get; init; }
}

/// <summary>見積り結果。カート画面・注文確認画面・注文確定処理が共通で使う。</summary>
public sealed class CheckoutQuote
{
    /// <summary>かごの明細（商品付き）。</summary>
    public List<CartItem> Items { get; init; } = [];
    /// <summary>金額計算の結果。</summary>
    public PricingResult Pricing { get; init; } = PricingCalculator.Calculate(new PricingInput());
    /// <summary>選択された配送方法。</summary>
    public ShippingMethod? Shipping { get; init; }
    /// <summary>選択された支払方法。</summary>
    public PaymentMethod? Payment { get; init; }
    /// <summary>適用されたクーポン。</summary>
    public Coupon? Coupon { get; init; }
    /// <summary>クーポンが適用できなかった理由。</summary>
    public string? CouponError { get; init; }
    /// <summary>在庫切れなどの警告。</summary>
    public List<string> Warnings { get; init; } = [];
    /// <summary>会員のポイント残高。</summary>
    public int AvailablePoints { get; init; }
    /// <summary>明細が 1 件も無いか。</summary>
    public bool IsEmpty => Items.Count == 0;
}

/// <summary>注文確定の入力。</summary>
public sealed record PlaceOrderRequest
{
    /// <summary>注文する会員 ID。</summary>
    public int CustomerId { get; init; }
    /// <summary>配送方法 ID。</summary>
    public int ShippingMethodId { get; init; }
    /// <summary>支払方法 ID。</summary>
    public int PaymentMethodId { get; init; }

    /// <summary>お届け先氏名。</summary>
    public string ShipToName { get; init; } = "";
    /// <summary>お届け先電話番号。</summary>
    public string? ShipToPhone { get; init; }
    /// <summary>郵便番号。</summary>
    public string ShipToPostalCode { get; init; } = "";
    /// <summary>都道府県。</summary>
    public string ShipToPrefecture { get; init; } = "";
    /// <summary>市区町村。</summary>
    public string ShipToCity { get; init; } = "";
    /// <summary>番地。</summary>
    public string ShipToAddress1 { get; init; } = "";
    /// <summary>建物名など。</summary>
    public string? ShipToAddress2 { get; init; }

    /// <summary>希望お届け日。</summary>
    public DateTime? DesiredDeliveryDate { get; init; }
    /// <summary>クーポンコード。</summary>
    public string? CouponCode { get; init; }
    /// <summary>利用ポイント。</summary>
    public int PointsUsed { get; init; }
    /// <summary>備考。</summary>
    public string? CustomerNote { get; init; }

    /// <summary>
    /// カード情報。オンラインカード決済のときだけ渡す。
    /// この値はメモリ上でのみ扱い、データベースにもログにも保存しない。
    /// </summary>
    public CardInput? Card { get; init; }

    /// <summary>3-D セキュア認証後に購入者を戻す URL。</summary>
    public string? ReturnUrl { get; init; }
}

/// <summary>注文の見積り・確定・参照を担当する。</summary>
public class CheckoutService(EcShopDbContext db, CartService cartService, SettingsService settings, PaymentService payments)
{
    /// <summary>有効な配送方法の一覧。</summary>
    public Task<List<ShippingMethod>> GetShippingMethodsAsync(CancellationToken ct = default)
        => db.ShippingMethods.AsNoTracking().Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync(ct);

    /// <summary>有効な支払方法の一覧。</summary>
    public Task<List<PaymentMethod>> GetPaymentMethodsAsync(CancellationToken ct = default)
        => db.PaymentMethods.AsNoTracking().Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync(ct);

    /// <summary>かごの内容と選択条件から金額を試算する。</summary>
    public async Task<CheckoutQuote> BuildQuoteAsync(CartOwner owner, QuoteOptions options, CancellationToken ct = default)
    {
        var cart = await cartService.GetCartWithItemsAsync(owner, ct);
        var items = cart.Items.Where(i => i.Product is not null).ToList();
        var warnings = await cartService.ValidateAsync(owner, ct);

        var customer = owner.CustomerId is { } cid
            ? await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cid, ct)
            : null;

        ShippingMethod? shipping = null;
        if (options.ShippingMethodId is { } sid)
            shipping = await db.ShippingMethods.AsNoTracking().FirstOrDefaultAsync(m => m.Id == sid && m.IsActive, ct);

        PaymentMethod? payment = null;
        if (options.PaymentMethodId is { } pid)
            payment = await db.PaymentMethods.AsNoTracking().FirstOrDefaultAsync(m => m.Id == pid && m.IsActive, ct);

        var lines = items
            .Select(i => new PricingLine(i.ProductId, i.Product!.UnitPrice, i.Product.TaxRate, i.Quantity))
            .ToList();
        var subtotalExcl = lines.Sum(l => l.LineAmountExcludingTax);

        Coupon? coupon = null;
        string? couponError = null;
        if (!string.IsNullOrWhiteSpace(options.CouponCode))
        {
            var check = await ValidateCouponAsync(options.CouponCode!, owner.CustomerId, subtotalExcl, ct);
            if (check.Succeeded) coupon = check.Value;
            else couponError = check.Error;
        }

        var pricing = PricingCalculator.Calculate(new PricingInput
        {
            Lines = lines,
            Coupon = coupon is null ? null : ToTerms(coupon),
            Shipping = shipping is null ? null : new ShippingTerms(shipping.Fee, shipping.FreeShippingThreshold),
            PaymentFee = payment?.Fee ?? 0m,
            RequestedPoints = options.PointsUsed,
            AvailablePoints = customer?.PointBalance ?? 0,
            PointEarnRate = await settings.GetPointEarnRateAsync(ct),
        });

        return new CheckoutQuote
        {
            Items = items,
            Pricing = pricing,
            Shipping = shipping,
            Payment = payment,
            Coupon = coupon,
            CouponError = couponError,
            Warnings = warnings,
            AvailablePoints = customer?.PointBalance ?? 0,
        };
    }

    /// <summary>クーポンコードが利用可能か検証する。</summary>
    public async Task<ServiceResult<Coupon>> ValidateCouponAsync(
        string code, int? customerId, decimal subtotalExcludingTax, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var coupon = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == normalized, ct);
        if (coupon is null || !coupon.IsActive)
            return ServiceResult<Coupon>.Fail("クーポンコードが見つかりません。");

        var now = DateTime.Now;
        if (now < coupon.ValidFrom) return ServiceResult<Coupon>.Fail("このクーポンはまだ利用できません。");
        if (now > coupon.ValidTo) return ServiceResult<Coupon>.Fail("このクーポンは有効期限が切れています。");

        if (coupon.UsageLimit > 0 && coupon.UsedCount >= coupon.UsageLimit)
            return ServiceResult<Coupon>.Fail("このクーポンは利用可能回数の上限に達しています。");

        if (subtotalExcludingTax < coupon.MinOrderAmount)
            return ServiceResult<Coupon>.Fail($"このクーポンは税抜 {coupon.MinOrderAmount:N0} 円以上のご注文で利用できます。");

        if (customerId is { } cid && coupon.PerCustomerLimit > 0)
        {
            var used = await db.CouponRedemptions.CountAsync(r => r.CouponId == coupon.Id && r.CustomerId == cid, ct);
            if (used >= coupon.PerCustomerLimit)
                return ServiceResult<Coupon>.Fail("このクーポンは既に利用済みです。");
        }

        return ServiceResult<Coupon>.Ok(coupon);
    }

    /// <summary>
    /// 注文を確定する。在庫の引き当て・ポイントの増減・クーポンの消し込み・かごの空化までを
    /// 1 つのトランザクションで行い、途中で在庫が足りなくなった場合はすべて取り消す。
    /// </summary>
    public async Task<ServiceResult<Order>> PlaceOrderAsync(PlaceOrderRequest request, CancellationToken ct = default)
    {
        var owner = new CartOwner(request.CustomerId, null);

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct);
        if (customer is null) return ServiceResult<Order>.Fail("会員情報が見つかりません。");

        var shipping = await db.ShippingMethods.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.ShippingMethodId && m.IsActive, ct);
        if (shipping is null) return ServiceResult<Order>.Fail("配送方法を選択してください。");

        var payment = await db.PaymentMethods.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.PaymentMethodId && m.IsActive, ct);
        if (payment is null) return ServiceResult<Order>.Fail("支払方法を選択してください。");

        var cart = await cartService.GetCartWithItemsAsync(owner, ct);
        var items = cart.Items.Where(i => i.Product is not null).ToList();
        if (items.Count == 0) return ServiceResult<Order>.Fail("かごに商品が入っていません。");

        var warnings = await cartService.ValidateAsync(owner, ct);
        if (warnings.Count > 0) return ServiceResult<Order>.Fail(string.Join(" ", warnings));

        var lines = items
            .Select(i => new PricingLine(i.ProductId, i.Product!.UnitPrice, i.Product.TaxRate, i.Quantity))
            .ToList();
        var subtotalExcl = lines.Sum(l => l.LineAmountExcludingTax);

        Coupon? coupon = null;
        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var check = await ValidateCouponAsync(request.CouponCode!, request.CustomerId, subtotalExcl, ct);
            if (!check.Succeeded) return ServiceResult<Order>.Fail(check.Error!);
            coupon = check.Value;
        }

        var pricing = PricingCalculator.Calculate(new PricingInput
        {
            Lines = lines,
            Coupon = coupon is null ? null : ToTerms(coupon),
            Shipping = new ShippingTerms(shipping.Fee, shipping.FreeShippingThreshold),
            PaymentFee = payment.Fee,
            RequestedPoints = request.PointsUsed,
            AvailablePoints = customer.PointBalance,
            PointEarnRate = await settings.GetPointEarnRateAsync(ct),
        });

        Order placedOrder;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var order = new Order
            {
                OrderNo = await GenerateOrderNoAsync(ct),
                CustomerId = customer.Id,
                Status = OrderStatus.Pending,
                OrderedAt = DateTime.Now,
                ShipToName = request.ShipToName,
                ShipToPhone = request.ShipToPhone,
                ShipToPostalCode = request.ShipToPostalCode,
                ShipToPrefecture = request.ShipToPrefecture,
                ShipToCity = request.ShipToCity,
                ShipToAddress1 = request.ShipToAddress1,
                ShipToAddress2 = request.ShipToAddress2,
                ShippingMethodId = shipping.Id,
                ShippingMethodName = shipping.Name,
                ShippingFee = pricing.ShippingFee,
                PaymentMethodId = payment.Id,
                PaymentMethodName = payment.Name,
                PaymentFee = pricing.PaymentFee,
                DesiredDeliveryDate = request.DesiredDeliveryDate,
                SubtotalExcludingTax = pricing.SubtotalExcludingTax,
                CouponDiscount = pricing.CouponDiscount,
                CouponId = coupon?.Id,
                CouponCode = coupon?.Code,
                Tax8 = pricing.Tax8,
                Tax10 = pricing.Tax10,
                PointsUsed = pricing.PointsUsed,
                GrandTotal = pricing.GrandTotal,
                PointsEarned = pricing.PointsEarned,
                CustomerNote = request.CustomerNote,
            };

            foreach (var item in items)
            {
                var p = item.Product!;
                order.Items.Add(new OrderItem
                {
                    ProductId = p.Id,
                    ProductCode = p.Code,
                    ProductName = p.Name,
                    ImageUrl = p.ImageUrl,
                    UnitPrice = p.UnitPrice,
                    TaxRate = p.TaxRate,
                    Quantity = item.Quantity,
                    LineAmountExcludingTax = p.UnitPrice * item.Quantity,
                });
            }

            order.Histories.Add(new OrderStatusHistory
            {
                ToStatus = OrderStatus.Pending,
                ChangedBy = customer.Email,
                Note = "注文を受け付けました。",
            });

            // 決済レコードは注文と同時に作る。決済代行会社への通信はトランザクションを抜けてから行う。
            order.Payment = payments.CreateForOrder(order, payment);

            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);

            // 在庫は条件付き UPDATE で引き当てる。0 件更新なら在庫不足として全体を取り消す。
            foreach (var item in items)
            {
                var affected = await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE Products SET StockQty = StockQty - {item.Quantity}, UpdatedAt = SYSDATETIME() WHERE Id = {item.ProductId} AND StockQty >= {item.Quantity}",
                    ct);
                if (affected == 0)
                {
                    await tx.RollbackAsync(ct);
                    return ServiceResult<Order>.Fail($"「{item.Product!.Name}」の在庫が不足しています。数量をご確認ください。");
                }

                var balance = await db.Products.AsNoTracking()
                    .Where(p => p.Id == item.ProductId).Select(p => p.StockQty).FirstAsync(ct);

                db.StockTransactions.Add(new StockTransaction
                {
                    ProductId = item.ProductId,
                    Type = StockTransactionType.Ship,
                    Quantity = -item.Quantity,
                    BalanceAfter = balance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} の引き当て",
                    CreatedBy = customer.Email,
                });
            }

            // ポイントの利用と付与。
            if (order.PointsUsed > 0)
            {
                customer.PointBalance -= order.PointsUsed;
                db.PointTransactions.Add(new PointTransaction
                {
                    CustomerId = customer.Id,
                    Type = PointTransactionType.Use,
                    Points = -order.PointsUsed,
                    BalanceAfter = customer.PointBalance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} で利用",
                });
            }
            if (order.PointsEarned > 0)
            {
                customer.PointBalance += order.PointsEarned;
                db.PointTransactions.Add(new PointTransaction
                {
                    CustomerId = customer.Id,
                    Type = PointTransactionType.Earn,
                    Points = order.PointsEarned,
                    BalanceAfter = customer.PointBalance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} の購入付与",
                });
            }

            // クーポンの消し込み。
            if (coupon is not null && order.CouponDiscount > 0)
            {
                var affected = await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE Coupons SET UsedCount = UsedCount + 1 WHERE Id = {coupon.Id} AND (UsageLimit = 0 OR UsedCount < UsageLimit)",
                    ct);
                if (affected == 0)
                {
                    await tx.RollbackAsync(ct);
                    return ServiceResult<Order>.Fail("クーポンが利用可能回数の上限に達しました。");
                }

                db.CouponRedemptions.Add(new CouponRedemption
                {
                    CouponId = coupon.Id,
                    CustomerId = customer.Id,
                    OrderId = order.Id,
                    DiscountAmount = order.CouponDiscount,
                });
            }

            // かごを空にする。
            var cartRows = await db.CartItems.Where(i => i.Cart!.CustomerId == customer.Id).ToListAsync(ct);
            db.CartItems.RemoveRange(cartRows);

            placedOrder = order;

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        // ここから先は決済代行会社との通信を伴うため、トランザクションの外で行う。
        // 外部システムの応答待ちでデータベースのロックを抱え続けないようにするため。
        var settlement = await payments.ProcessAsync(
            placedOrder.Id, request.Card, request.ReturnUrl, customer.Email, ct);

        if (!settlement.Succeeded)
        {
            // 決済が通らなかった注文は成立させない。在庫・ポイント・クーポンを戻し、
            // やり直せるように、かごの中身も元に戻す。
            await CancelCoreAsync(placedOrder, customer, "決済に失敗したため注文を取り消しました。", customer.Email, ct);
            await cartService.RestoreFromOrderAsync(customer.Id, placedOrder, ct);
            return ServiceResult<Order>.Fail(settlement.Error!);
        }

        return ServiceResult<Order>.Ok(placedOrder);
    }

    /// <summary>会員の注文履歴。</summary>
    public async Task<PagedResult<Order>> GetOrdersAsync(int customerId, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Orders.AsNoTracking().Where(o => o.CustomerId == customerId);
        var total = await q.CountAsync(ct);
        var items = await q.Include(o => o.Items).Include(o => o.Payment)
            .OrderByDescending(o => o.OrderedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<Order> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    /// <summary>会員の注文 1 件を取得する。他人の注文は取得できない。</summary>
    public Task<Order?> GetOrderAsync(int orderId, int customerId, CancellationToken ct = default)
        => db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Histories.OrderBy(h => h.ChangedAt))
            .Include(o => o.Payment)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId, ct);

    /// <summary>会員による注文キャンセル。出荷前のみ可能。</summary>
    public async Task<ServiceResult> CancelByCustomerAsync(int orderId, int customerId, string reason, CancellationToken ct = default)
    {
        var order = await db.Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId, ct);
        if (order is null) return ServiceResult.Fail("注文が見つかりません。");
        if (!order.IsCancellable) return ServiceResult.Fail("この注文は既に出荷手続きに入っているためキャンセルできません。");

        var customer = await db.Customers.FirstAsync(c => c.Id == customerId, ct);
        return await CancelCoreAsync(order, customer, reason, customer.Email, ct);
    }

    /// <summary>
    /// 決済が完了しなかった注文を取り消し、かごの中身を元に戻す。
    /// 3-D セキュアの認証に失敗した場合など、注文確定後に決済が確定しなかったときに使う。
    /// </summary>
    public async Task<ServiceResult> AbandonForPaymentFailureAsync(
        int orderId, int customerId, string reason, CancellationToken ct = default)
    {
        var order = await db.Orders.Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId, ct);
        if (order is null) return ServiceResult.Fail("注文が見つかりません。");
        if (order.Status is OrderStatus.Cancelled or OrderStatus.Refunded) return ServiceResult.Ok();

        var customer = await db.Customers.FirstAsync(c => c.Id == customerId, ct);
        var result = await CancelCoreAsync(order, customer, reason, customer.Email, ct);
        if (result.Succeeded) await cartService.RestoreFromOrderAsync(customerId, order, ct);
        return result;
    }

    /// <summary>
    /// キャンセル処理の本体。決済の清算（与信取消または返金）を先に済ませてから、
    /// 在庫・ポイント・クーポンを元に戻す。
    /// </summary>
    internal async Task<ServiceResult> CancelCoreAsync(
        Order order, Customer customer, string reason, string actor, CancellationToken ct)
    {
        // 決済代行会社との通信はトランザクションの外で先に行う。
        // 取消・返金に失敗した場合は、決済だけが残る事態を避けるためキャンセル自体を中止する。
        var settled = await payments.SettleForCancellationAsync(order.Id, actor, ct);
        if (!settled.Succeeded)
            return ServiceResult.Fail($"決済の取消・返金に失敗したため、キャンセルできませんでした。{settled.Error}");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var from = order.Status;
            order.Status = OrderStatus.Cancelled;
            order.CancelledAt = DateTime.Now;
            order.CancelReason = reason;

            foreach (var item in order.Items)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE Products SET StockQty = StockQty + {item.Quantity}, UpdatedAt = SYSDATETIME() WHERE Id = {item.ProductId}", ct);

                var balance = await db.Products.AsNoTracking()
                    .Where(p => p.Id == item.ProductId).Select(p => p.StockQty).FirstAsync(ct);

                db.StockTransactions.Add(new StockTransaction
                {
                    ProductId = item.ProductId,
                    Type = StockTransactionType.Return,
                    Quantity = item.Quantity,
                    BalanceAfter = balance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} のキャンセルによる戻し",
                    CreatedBy = actor,
                });
            }

            // 付与済みポイントを取り消し、利用したポイントを返す。
            if (order.PointsEarned > 0)
            {
                customer.PointBalance -= order.PointsEarned;
                if (customer.PointBalance < 0) customer.PointBalance = 0;
                db.PointTransactions.Add(new PointTransaction
                {
                    CustomerId = customer.Id,
                    Type = PointTransactionType.Adjust,
                    Points = -order.PointsEarned,
                    BalanceAfter = customer.PointBalance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} のキャンセルによる付与取消",
                });
            }
            if (order.PointsUsed > 0)
            {
                customer.PointBalance += order.PointsUsed;
                db.PointTransactions.Add(new PointTransaction
                {
                    CustomerId = customer.Id,
                    Type = PointTransactionType.Restore,
                    Points = order.PointsUsed,
                    BalanceAfter = customer.PointBalance,
                    OrderId = order.Id,
                    Note = $"注文 {order.OrderNo} のキャンセルによる返還",
                });
            }

            // クーポンの利用実績を戻す。
            if (order.CouponId is { } couponId)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE Coupons SET UsedCount = CASE WHEN UsedCount > 0 THEN UsedCount - 1 ELSE 0 END WHERE Id = {couponId}", ct);
                var redemptions = await db.CouponRedemptions.Where(r => r.OrderId == order.Id).ToListAsync(ct);
                db.CouponRedemptions.RemoveRange(redemptions);
            }

            db.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                FromStatus = from,
                ToStatus = OrderStatus.Cancelled,
                ChangedBy = actor,
                Note = reason,
            });

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return ServiceResult.Ok();
        }
        catch (Exception)
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>注文番号を採番する（yyyyMMdd-連番）。</summary>
    private async Task<string> GenerateOrderNoAsync(CancellationToken ct)
    {
        var prefix = DateTime.Now.ToString("yyyyMMdd") + "-";
        var last = await db.Orders.AsNoTracking()
            .Where(o => o.OrderNo.StartsWith(prefix))
            .OrderByDescending(o => o.OrderNo)
            .Select(o => o.OrderNo)
            .FirstOrDefaultAsync(ct);

        var seq = 1;
        if (last is not null && int.TryParse(last[prefix.Length..], out var n)) seq = n + 1;
        return prefix + seq.ToString("D4");
    }

    private static CouponTerms ToTerms(Coupon c)
        => new(c.DiscountType, c.DiscountValue, c.MinOrderAmount, c.MaxDiscountAmount);
}
