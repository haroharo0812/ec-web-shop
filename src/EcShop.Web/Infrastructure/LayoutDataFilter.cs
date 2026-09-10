using EcShop.Core.Entities;
using EcShop.Core.Services;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EcShop.Web.Infrastructure;

/// <summary>共通レイアウトが必要とする情報（サイト名・カテゴリ・かご件数）を毎リクエスト用意する。</summary>
public class LayoutDataFilter(SettingsService settings, CatalogService catalog, CartService carts, CartCookieAccessor cartCookie)
    : IAsyncActionFilter
{
    /// <summary>ViewData に入れるサイト名のキー。</summary>
    public const string SiteNameKey = "SiteName";
    /// <summary>ViewData に入れるカテゴリツリーのキー。</summary>
    public const string CategoriesKey = "HeaderCategories";
    /// <summary>ViewData に入れるかご件数のキー。</summary>
    public const string CartCountKey = "CartItemCount";

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.Controller is Microsoft.AspNetCore.Mvc.Controller controller)
        {
            var isAdminArea = context.RouteData.Values.TryGetValue("area", out var area)
                              && string.Equals(area?.ToString(), "Admin", StringComparison.OrdinalIgnoreCase);

            controller.ViewData[SiteNameKey] = await settings.GetStringAsync(SettingsService.KeySiteName, "Claude Store");

            if (!isAdminArea)
            {
                controller.ViewData[CategoriesKey] = await catalog.GetCategoryTreeAsync();
                var owner = cartCookie.GetOwner(createIfMissing: false);
                controller.ViewData[CartCountKey] = owner.IsValid ? await carts.GetItemCountAsync(owner) : 0;
            }
        }

        await next();
    }
}

/// <summary>ビューから ViewData のレイアウト情報を型付きで取り出すための拡張。</summary>
public static class LayoutDataExtensions
{
    /// <summary>サイト名。</summary>
    public static string SiteName(this Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary viewData)
        => viewData[LayoutDataFilter.SiteNameKey] as string ?? "Claude Store";

    /// <summary>ヘッダー用のカテゴリツリー。</summary>
    public static List<Category> HeaderCategories(this Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary viewData)
        => viewData[LayoutDataFilter.CategoriesKey] as List<Category> ?? [];

    /// <summary>かごに入っている点数。</summary>
    public static int CartItemCount(this Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary viewData)
        => viewData[LayoutDataFilter.CartCountKey] as int? ?? 0;
}
