using EcShop.Core.Data;
using EcShop.Core.Payments;
using EcShop.Core.Services;
using EcShop.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("EcShop")
    ?? throw new InvalidOperationException("接続文字列 'EcShop' が設定されていません。");

// 疑似決済会社は加盟店側とは別の接続で動く想定のため、DbContext をファクトリから作れるようにする。
builder.Services.AddDbContextFactory<EcShopDbContext>(options =>
    options.UseSqlServer(connectionString, EcShopDbOptions.Configure));
builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<EcShopDbContext>>().CreateDbContext());

// ---- 決済連携 ----
var paymentOptions = builder.Configuration.GetSection(PaymentOptions.SectionName).Get<PaymentOptions>()
                     ?? new PaymentOptions();
builder.Services.AddSingleton(paymentOptions);
builder.Services.AddScoped<SandboxPaymentProcessor>();

if (string.Equals(paymentOptions.Transport, PaymentOptions.TransportRest, StringComparison.OrdinalIgnoreCase))
{
    // 決済代行会社の REST API を HTTP で呼ぶ。実際の決済代行会社に切り替える場合もこの経路を使う。
    builder.Services.AddHttpClient<IPaymentGateway, RestPaymentGateway>(client =>
    {
        client.BaseAddress = new Uri(paymentOptions.RestBaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(paymentOptions.TimeoutSeconds);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", paymentOptions.ApiKey);
    });
}
else
{
    // 既定はプロセス内の疑似決済会社。ネットワークが無くても決済連携を最後まで動かせる。
    builder.Services.AddScoped<IPaymentGateway, SandboxPaymentGateway>();
}

builder.Services.AddScoped<PaymentGatewayRegistry>();
builder.Services.AddScoped<PaymentService>();

builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AdminService>();

// 決済通知の送信（サンドボックスの入金シミュレーション）で使う。
builder.Services.AddHttpClient();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CartCookieAccessor>();
builder.Services.AddScoped<LayoutDataFilter>();

// 会員用と管理用でログイン状態を分けるため、Cookie 認証スキームを 2 つ登録する。
builder.Services
    .AddAuthentication(AuthSchemes.Customer)
    .AddCookie(AuthSchemes.Customer, options =>
    {
        options.Cookie.Name = "ecshop.customer";
        options.LoginPath = "/account/login";
        options.LogoutPath = "/account/logout";
        options.AccessDeniedPath = "/account/login";
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;

        // 会員が削除・無効化されたあとも Cookie だけが残らないよう、毎回存在を確認する。
        options.Events.OnValidatePrincipal = async ctx =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<EcShopDbContext>();
            var id = ctx.Principal.GetCustomerId();
            var alive = id is { } customerId
                        && await db.Customers.AsNoTracking().AnyAsync(c => c.Id == customerId && c.IsActive);
            if (!alive)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(AuthSchemes.Customer);
            }
        };
    })
    .AddCookie(AuthSchemes.Admin, options =>
    {
        options.Cookie.Name = "ecshop.admin";
        options.LoginPath = "/admin/auth/login";
        options.LogoutPath = "/admin/auth/logout";
        options.AccessDeniedPath = "/admin/auth/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Events.OnValidatePrincipal = async ctx =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<EcShopDbContext>();
            var raw = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var alive = int.TryParse(raw, out var adminId)
                        && await db.AdminUsers.AsNoTracking().AnyAsync(a => a.Id == adminId && a.IsActive);
            if (!alive)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(AuthSchemes.Admin);
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthPolicies.Customer, policy => policy
        .AddAuthenticationSchemes(AuthSchemes.Customer).RequireAuthenticatedUser());
    options.AddPolicy(AuthPolicies.Admin, policy => policy
        .AddAuthenticationSchemes(AuthSchemes.Admin).RequireAuthenticatedUser());
    options.AddPolicy(AuthPolicies.Administrator, policy => policy
        .AddAuthenticationSchemes(AuthSchemes.Admin).RequireAuthenticatedUser()
        .RequireClaim(AuthClaims.AdminRole, EcShop.Core.Enums.AdminRole.Administrator.ToString()));
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<LayoutDataFilter>();
});

var app = builder.Build();

// 起動時にデータベースを作成し、初期データを投入する（ローカル検証用）。
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EcShopDbContext>();
    await DataSeeder.InitializeAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/home/error");
    app.UseHsts();
    app.UseHttpsRedirection();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseStatusCodePagesWithReExecute("/home/status/{0}");
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

/// <summary>統合テストからアプリを起動できるようにするための公開マーカー。</summary>
public partial class Program;
