using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>かごの持ち主。ログイン済みなら会員 ID、未ログインなら Cookie のキーで識別する。</summary>
/// <param name="CustomerId">会員 ID。未ログインなら null。</param>
/// <param name="SessionKey">未ログイン時の識別キー。</param>
public readonly record struct CartOwner(int? CustomerId, string? SessionKey)
{
    /// <summary>会員のかごか。</summary>
    public bool IsMember => CustomerId.HasValue;

    /// <summary>かごを特定できる情報を持っているか。</summary>
    public bool IsValid => CustomerId.HasValue || !string.IsNullOrEmpty(SessionKey);
}

/// <summary>買い物かごの操作。</summary>
public class CartService(EcShopDbContext db)
{
    /// <summary>かごを取得する。無ければ作る。</summary>
    public async Task<Cart> GetOrCreateCartAsync(CartOwner owner, CancellationToken ct = default)
    {
        var cart = await FindCartAsync(owner, tracking: true, ct);
        if (cart is not null) return cart;

        cart = new Cart
        {
            CustomerId = owner.CustomerId,
            SessionKey = owner.CustomerId.HasValue ? null : owner.SessionKey,
        };
        db.Carts.Add(cart);
        await db.SaveChangesAsync(ct);
        return cart;
    }

    /// <summary>明細つきでかごを取得する。無ければ空のかご（未保存）を返す。</summary>
    public async Task<Cart> GetCartWithItemsAsync(CartOwner owner, CancellationToken ct = default)
    {
        if (!owner.IsValid) return new Cart();

        var cart = await db.Carts.AsNoTracking()
            .Include(c => c.Items.OrderBy(i => i.AddedAt))
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.Category)
            .FirstOrDefaultAsync(CartPredicate(owner), ct);

        return cart ?? new Cart();
    }

    /// <summary>かご内の合計点数（ヘッダーのバッジ表示用）。</summary>
    public async Task<int> GetItemCountAsync(CartOwner owner, CancellationToken ct = default)
    {
        if (!owner.IsValid) return 0;

        var cartId = await db.Carts.AsNoTracking().Where(CartPredicate(owner))
            .Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        if (cartId is null) return 0;

        return await db.CartItems.AsNoTracking()
            .Where(i => i.CartId == cartId.Value)
            .SumAsync(i => (int?)i.Quantity, ct) ?? 0;
    }

    /// <summary>商品をかごに入れる。既に入っていれば数量を足す。</summary>
    public async Task<ServiceResult> AddAsync(CartOwner owner, int productId, int quantity, CancellationToken ct = default)
    {
        if (quantity <= 0) return ServiceResult.Fail("数量は 1 以上で指定してください。");

        var product = await db.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == productId && p.IsPublished, ct);
        if (product is null) return ServiceResult.Fail("商品が見つかりません。");

        var cart = await GetOrCreateCartAsync(owner, ct);
        var item = await db.CartItems.FirstOrDefaultAsync(i => i.CartId == cart.Id && i.ProductId == productId, ct);

        var newQty = (item?.Quantity ?? 0) + quantity;

        if (newQty > product.MaxOrderQty)
            return ServiceResult.Fail($"「{product.Name}」は 1 回のご注文につき {product.MaxOrderQty} 個までです。");
        if (newQty > product.StockQty)
            return ServiceResult.Fail(product.StockQty <= 0
                ? $"「{product.Name}」は在庫切れです。"
                : $"「{product.Name}」の在庫は残り {product.StockQty} 個です。");

        if (item is null)
        {
            db.CartItems.Add(new CartItem { CartId = cart.Id, ProductId = productId, Quantity = newQty });
        }
        else
        {
            item.Quantity = newQty;
        }

        await TouchCartAsync(cart.Id, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>かご明細の数量を変更する。0 以下なら明細を削除する。</summary>
    public async Task<ServiceResult> UpdateQuantityAsync(CartOwner owner, int cartItemId, int quantity, CancellationToken ct = default)
    {
        var item = await db.CartItems.Include(i => i.Cart).Include(i => i.Product)
            .FirstOrDefaultAsync(i => i.Id == cartItemId, ct);
        if (item is null || !OwnsCart(item.Cart, owner)) return ServiceResult.Fail("対象の明細が見つかりません。");

        if (quantity <= 0)
        {
            db.CartItems.Remove(item);
            await TouchCartAsync(item.CartId, ct);
            await db.SaveChangesAsync(ct);
            return ServiceResult.Ok();
        }

        var product = item.Product!;
        if (quantity > product.MaxOrderQty)
            return ServiceResult.Fail($"「{product.Name}」は 1 回のご注文につき {product.MaxOrderQty} 個までです。");
        if (quantity > product.StockQty)
            return ServiceResult.Fail($"「{product.Name}」の在庫は残り {product.StockQty} 個です。");

        item.Quantity = quantity;
        await TouchCartAsync(item.CartId, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>かご明細を削除する。</summary>
    public async Task<ServiceResult> RemoveAsync(CartOwner owner, int cartItemId, CancellationToken ct = default)
        => await UpdateQuantityAsync(owner, cartItemId, 0, ct);

    /// <summary>かごを空にする。</summary>
    public async Task ClearAsync(CartOwner owner, CancellationToken ct = default)
    {
        var cart = await FindCartAsync(owner, tracking: true, ct);
        if (cart is null) return;
        var items = await db.CartItems.Where(i => i.CartId == cart.Id).ToListAsync(ct);
        db.CartItems.RemoveRange(items);
        cart.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// ログイン時に未ログインのかごを会員のかごへ統合する。
    /// 同じ商品は数量を合算し、在庫・上限を超える分は切り詰める。
    /// </summary>
    public async Task MergeGuestCartAsync(string? sessionKey, int customerId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(sessionKey)) return;

        var guestCart = await db.Carts.Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.SessionKey == sessionKey && c.CustomerId == null, ct);
        if (guestCart is null || guestCart.Items.Count == 0)
        {
            if (guestCart is not null) db.Carts.Remove(guestCart);
            await db.SaveChangesAsync(ct);
            return;
        }

        var memberCart = await db.Carts.Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);
        if (memberCart is null)
        {
            memberCart = new Cart { CustomerId = customerId };
            db.Carts.Add(memberCart);
            await db.SaveChangesAsync(ct);
        }

        var productIds = guestCart.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        foreach (var gi in guestCart.Items)
        {
            if (!products.TryGetValue(gi.ProductId, out var product) || !product.IsPublished) continue;

            var existing = memberCart.Items.FirstOrDefault(i => i.ProductId == gi.ProductId);
            var target = (existing?.Quantity ?? 0) + gi.Quantity;
            target = Math.Min(target, product.MaxOrderQty);
            target = Math.Min(target, product.StockQty);
            if (target <= 0) continue;

            if (existing is null)
                memberCart.Items.Add(new CartItem { ProductId = gi.ProductId, Quantity = target });
            else
                existing.Quantity = target;
        }

        memberCart.UpdatedAt = DateTime.Now;
        db.CartItems.RemoveRange(guestCart.Items);
        db.Carts.Remove(guestCart);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// 決済に失敗して注文を取り消したときに、注文明細からかごを元に戻す。
    /// 購入者が入力し直さずにやり直せるようにするため。
    /// </summary>
    public async Task RestoreFromOrderAsync(int customerId, Order order, CancellationToken ct = default)
    {
        var cart = await GetOrCreateCartAsync(new CartOwner(customerId, null), ct);

        var productIds = order.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        var existing = await db.CartItems.Where(i => i.CartId == cart.Id).ToListAsync(ct);

        foreach (var item in order.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || !product.IsPublished) continue;

            var target = Math.Min(item.Quantity, Math.Min(product.MaxOrderQty, product.StockQty));
            if (target <= 0) continue;

            var line = existing.FirstOrDefault(i => i.ProductId == item.ProductId);
            if (line is null)
                db.CartItems.Add(new CartItem { CartId = cart.Id, ProductId = item.ProductId, Quantity = target });
            else
                line.Quantity = Math.Max(line.Quantity, target);
        }

        cart.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>かご内の在庫・公開状態を検証し、問題があれば警告文を返す。</summary>
    public async Task<List<string>> ValidateAsync(CartOwner owner, CancellationToken ct = default)
    {
        var warnings = new List<string>();
        var cart = await GetCartWithItemsAsync(owner, ct);
        foreach (var item in cart.Items)
        {
            var p = item.Product;
            if (p is null || !p.IsPublished)
            {
                warnings.Add("販売を終了した商品がかごに含まれています。削除してからお進みください。");
                continue;
            }
            if (p.StockQty <= 0)
                warnings.Add($"「{p.Name}」は在庫切れです。");
            else if (item.Quantity > p.StockQty)
                warnings.Add($"「{p.Name}」の在庫が不足しています（残り {p.StockQty} 個）。");
            if (item.Quantity > p.MaxOrderQty)
                warnings.Add($"「{p.Name}」は 1 回のご注文につき {p.MaxOrderQty} 個までです。");
        }
        return warnings;
    }

    private async Task<Cart?> FindCartAsync(CartOwner owner, bool tracking, CancellationToken ct)
    {
        if (!owner.IsValid) return null;
        var q = tracking ? db.Carts : db.Carts.AsNoTracking();
        return await q.FirstOrDefaultAsync(CartPredicate(owner), ct);
    }

    private static System.Linq.Expressions.Expression<Func<Cart, bool>> CartPredicate(CartOwner owner)
    {
        if (owner.CustomerId is { } cid) return c => c.CustomerId == cid;
        var key = owner.SessionKey;
        return c => c.CustomerId == null && c.SessionKey == key;
    }

    private static bool OwnsCart(Cart? cart, CartOwner owner)
    {
        if (cart is null) return false;
        return owner.CustomerId is { } cid
            ? cart.CustomerId == cid
            : cart.CustomerId == null && cart.SessionKey == owner.SessionKey;
    }

    private async Task TouchCartAsync(int cartId, CancellationToken ct)
    {
        var cart = await db.Carts.FirstOrDefaultAsync(c => c.Id == cartId, ct);
        if (cart is not null) cart.UpdatedAt = DateTime.Now;
    }
}
