using System.Security.Claims;

namespace EcShop.Web.Infrastructure;

/// <summary>Cookie 認証スキームの名前。</summary>
public static class AuthSchemes
{
    /// <summary>会員（購入者）用。</summary>
    public const string Customer = "CustomerAuth";
    /// <summary>管理画面用。</summary>
    public const string Admin = "AdminAuth";
}

/// <summary>認可ポリシー名。</summary>
public static class AuthPolicies
{
    /// <summary>ログイン済みの会員。</summary>
    public const string Customer = "CustomerOnly";
    /// <summary>ログイン済みの管理者（Staff を含む）。</summary>
    public const string Admin = "AdminOnly";
    /// <summary>Administrator ロールのみ。</summary>
    public const string Administrator = "AdministratorOnly";
}

/// <summary>独自クレームの名前。</summary>
public static class AuthClaims
{
    /// <summary>管理者ロール。</summary>
    public const string AdminRole = "ecshop:adminrole";
}

/// <summary>ログイン中のユーザー情報を取り出すための拡張。</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>ログイン中の会員 ID。未ログインなら null。</summary>
    public static int? GetCustomerId(this ClaimsPrincipal? user)
    {
        var value = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : null;
    }

    /// <summary>ログイン中の会員の表示名。</summary>
    public static string? GetDisplayName(this ClaimsPrincipal? user)
        => user?.FindFirstValue(ClaimTypes.Name);

    /// <summary>ログイン中の管理者のロール名。</summary>
    public static string? GetAdminRole(this ClaimsPrincipal? user)
        => user?.FindFirstValue(AuthClaims.AdminRole);
}
