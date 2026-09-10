using EcShop.Core.Services;

namespace EcShop.Web.Infrastructure;

/// <summary>
/// 未ログイン時の買い物かごを識別する Cookie を扱う。
/// ログイン済みの場合は会員 ID を、未ログインの場合は Cookie の GUID をかごの鍵にする。
/// </summary>
public class CartCookieAccessor(IHttpContextAccessor accessor)
{
    private const string CookieName = "ecshop.cart";

    /// <summary>現在のリクエストのかごの持ち主を返す。未ログインで Cookie が無ければ発行する。</summary>
    public CartOwner GetOwner(bool createIfMissing = true)
    {
        var http = accessor.HttpContext;
        if (http is null) return new CartOwner(null, null);

        var customerId = http.User.GetCustomerId();
        if (customerId is not null) return new CartOwner(customerId, null);

        var key = http.Request.Cookies[CookieName];
        if (string.IsNullOrEmpty(key))
        {
            if (!createIfMissing) return new CartOwner(null, null);

            key = Guid.NewGuid().ToString("N");
            http.Response.Cookies.Append(CookieName, key, new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = http.Request.IsHttps,
                Expires = DateTimeOffset.Now.AddDays(30),
            });
        }
        return new CartOwner(null, key);
    }

    /// <summary>未ログイン時のかごの鍵（ログイン時の引き継ぎに使う）。</summary>
    public string? GetGuestKey() => accessor.HttpContext?.Request.Cookies[CookieName];

    /// <summary>ログイン後、未ログイン用の Cookie を破棄する。</summary>
    public void ClearGuestKey()
    {
        accessor.HttpContext?.Response.Cookies.Delete(CookieName);
    }
}
