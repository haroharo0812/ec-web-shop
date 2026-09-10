using EcShop.Core.Common;
using EcShop.Core.Data;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>会員登録の入力。</summary>
public sealed class RegisterRequest
{
    /// <summary>メールアドレス（ログイン ID）。</summary>
    public string Email { get; init; } = "";
    /// <summary>パスワード。</summary>
    public string Password { get; init; } = "";
    /// <summary>氏名。</summary>
    public string Name { get; init; } = "";
    /// <summary>フリガナ。</summary>
    public string? NameKana { get; init; }
    /// <summary>電話番号。</summary>
    public string? Phone { get; init; }
    /// <summary>郵便番号。</summary>
    public string? PostalCode { get; init; }
    /// <summary>都道府県。</summary>
    public string? Prefecture { get; init; }
    /// <summary>市区町村。</summary>
    public string? City { get; init; }
    /// <summary>番地。</summary>
    public string? Address1 { get; init; }
    /// <summary>建物名など。</summary>
    public string? Address2 { get; init; }
}

/// <summary>会員のアカウント操作（登録・認証・プロフィール・住所・お気に入り）。</summary>
public class AccountService(EcShopDbContext db, SettingsService settings)
{
    /// <summary>会員を新規登録する。</summary>
    public async Task<ServiceResult<Customer>> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email)) return ServiceResult<Customer>.Fail("メールアドレスを入力してください。");
        if (request.Password.Length < 8) return ServiceResult<Customer>.Fail("パスワードは 8 文字以上で設定してください。");

        if (await db.Customers.AnyAsync(c => c.Email == email, ct))
            return ServiceResult<Customer>.Fail("このメールアドレスは既に登録されています。");

        var bonus = await settings.GetIntAsync(SettingsService.KeySignupBonusPoints, 0, ct);

        var customer = new Customer
        {
            Email = email,
            PasswordHash = PasswordHasher.Hash(request.Password),
            Name = request.Name.Trim(),
            NameKana = request.NameKana?.Trim(),
            Phone = request.Phone?.Trim(),
            PostalCode = request.PostalCode?.Trim(),
            Prefecture = request.Prefecture?.Trim(),
            City = request.City?.Trim(),
            Address1 = request.Address1?.Trim(),
            Address2 = request.Address2?.Trim(),
            PointBalance = bonus,
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);

        if (bonus > 0)
        {
            db.PointTransactions.Add(new PointTransaction
            {
                CustomerId = customer.Id,
                Type = PointTransactionType.Adjust,
                Points = bonus,
                BalanceAfter = bonus,
                Note = "新規会員登録ボーナス",
            });
        }

        // 登録住所が揃っていれば、既定のお届け先として住所帳にも登録する。
        if (!string.IsNullOrWhiteSpace(request.PostalCode) && !string.IsNullOrWhiteSpace(request.Address1))
        {
            db.CustomerAddresses.Add(new CustomerAddress
            {
                CustomerId = customer.Id,
                Label = "登録住所",
                RecipientName = customer.Name,
                Phone = customer.Phone,
                PostalCode = customer.PostalCode ?? "",
                Prefecture = customer.Prefecture ?? "",
                City = customer.City ?? "",
                Address1 = customer.Address1 ?? "",
                Address2 = customer.Address2,
                IsDefault = true,
            });
        }

        await db.SaveChangesAsync(ct);
        return ServiceResult<Customer>.Ok(customer);
    }

    /// <summary>メールアドレスとパスワードで認証する。</summary>
    public async Task<ServiceResult<Customer>> AuthenticateAsync(string email, string password, CancellationToken ct = default)
    {
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Email == normalized, ct);

        if (customer is null || !PasswordHasher.Verify(password ?? "", customer.PasswordHash))
            return ServiceResult<Customer>.Fail("メールアドレスまたはパスワードが正しくありません。");

        if (!customer.IsActive)
            return ServiceResult<Customer>.Fail("このアカウントは現在ご利用いただけません。");

        customer.LastLoginAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return ServiceResult<Customer>.Ok(customer);
    }

    /// <summary>会員を取得する。</summary>
    public Task<Customer?> GetAsync(int customerId, CancellationToken ct = default)
        => db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, ct);

    /// <summary>プロフィールを更新する。</summary>
    public async Task<ServiceResult> UpdateProfileAsync(int customerId, RegisterRequest request, CancellationToken ct = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null) return ServiceResult.Fail("会員情報が見つかりません。");

        customer.Name = request.Name.Trim();
        customer.NameKana = request.NameKana?.Trim();
        customer.Phone = request.Phone?.Trim();
        customer.PostalCode = request.PostalCode?.Trim();
        customer.Prefecture = request.Prefecture?.Trim();
        customer.City = request.City?.Trim();
        customer.Address1 = request.Address1?.Trim();
        customer.Address2 = request.Address2?.Trim();

        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>パスワードを変更する。</summary>
    public async Task<ServiceResult> ChangePasswordAsync(int customerId, string current, string next, CancellationToken ct = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null) return ServiceResult.Fail("会員情報が見つかりません。");
        if (!PasswordHasher.Verify(current, customer.PasswordHash))
            return ServiceResult.Fail("現在のパスワードが正しくありません。");
        if (next.Length < 8) return ServiceResult.Fail("新しいパスワードは 8 文字以上で設定してください。");

        customer.PasswordHash = PasswordHasher.Hash(next);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>住所帳を取得する。</summary>
    public Task<List<CustomerAddress>> GetAddressesAsync(int customerId, CancellationToken ct = default)
        => db.CustomerAddresses.AsNoTracking().Where(a => a.CustomerId == customerId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToListAsync(ct);

    /// <summary>お届け先を追加・更新する。</summary>
    public async Task<ServiceResult> SaveAddressAsync(int customerId, CustomerAddress address, CancellationToken ct = default)
    {
        CustomerAddress entity;
        if (address.Id == 0)
        {
            entity = new CustomerAddress { CustomerId = customerId };
            db.CustomerAddresses.Add(entity);
        }
        else
        {
            var found = await db.CustomerAddresses.FirstOrDefaultAsync(a => a.Id == address.Id && a.CustomerId == customerId, ct);
            if (found is null) return ServiceResult.Fail("お届け先が見つかりません。");
            entity = found;
        }

        entity.Label = address.Label.Trim();
        entity.RecipientName = address.RecipientName.Trim();
        entity.Phone = address.Phone?.Trim();
        entity.PostalCode = address.PostalCode.Trim();
        entity.Prefecture = address.Prefecture.Trim();
        entity.City = address.City.Trim();
        entity.Address1 = address.Address1.Trim();
        entity.Address2 = address.Address2?.Trim();
        entity.IsDefault = address.IsDefault;

        await db.SaveChangesAsync(ct);

        if (entity.IsDefault)
        {
            var others = await db.CustomerAddresses
                .Where(a => a.CustomerId == customerId && a.Id != entity.Id && a.IsDefault).ToListAsync(ct);
            foreach (var o in others) o.IsDefault = false;
            await db.SaveChangesAsync(ct);
        }

        return ServiceResult.Ok();
    }

    /// <summary>お届け先を削除する。</summary>
    public async Task<ServiceResult> DeleteAddressAsync(int customerId, int addressId, CancellationToken ct = default)
    {
        var found = await db.CustomerAddresses.FirstOrDefaultAsync(a => a.Id == addressId && a.CustomerId == customerId, ct);
        if (found is null) return ServiceResult.Fail("お届け先が見つかりません。");
        db.CustomerAddresses.Remove(found);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>ポイント履歴。</summary>
    public Task<List<PointTransaction>> GetPointHistoryAsync(int customerId, int take, CancellationToken ct = default)
        => db.PointTransactions.AsNoTracking().Where(p => p.CustomerId == customerId)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(take).ToListAsync(ct);

    /// <summary>お気に入り一覧。</summary>
    public Task<List<Favorite>> GetFavoritesAsync(int customerId, CancellationToken ct = default)
        => db.Favorites.AsNoTracking().Include(f => f.Product!).ThenInclude(p => p.Category)
            .Where(f => f.CustomerId == customerId && f.Product!.IsPublished)
            .OrderByDescending(f => f.CreatedAt).ToListAsync(ct);

    /// <summary>お気に入りの登録／解除を切り替え、登録後の状態を返す。</summary>
    public async Task<bool> ToggleFavoriteAsync(int customerId, int productId, CancellationToken ct = default)
    {
        var existing = await db.Favorites.FirstOrDefaultAsync(f => f.CustomerId == customerId && f.ProductId == productId, ct);
        if (existing is not null)
        {
            db.Favorites.Remove(existing);
            await db.SaveChangesAsync(ct);
            return false;
        }

        db.Favorites.Add(new Favorite { CustomerId = customerId, ProductId = productId });
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>その商品がお気に入り登録済みか。</summary>
    public Task<bool> IsFavoriteAsync(int customerId, int productId, CancellationToken ct = default)
        => db.Favorites.AsNoTracking().AnyAsync(f => f.CustomerId == customerId && f.ProductId == productId, ct);

    /// <summary>管理者を認証する。</summary>
    public async Task<ServiceResult<AdminUser>> AuthenticateAdminAsync(string loginId, string password, CancellationToken ct = default)
    {
        var id = (loginId ?? "").Trim();
        var admin = await db.AdminUsers.FirstOrDefaultAsync(a => a.LoginId == id, ct);

        if (admin is null || !PasswordHasher.Verify(password ?? "", admin.PasswordHash))
            return ServiceResult<AdminUser>.Fail("ログイン ID またはパスワードが正しくありません。");
        if (!admin.IsActive)
            return ServiceResult<AdminUser>.Fail("このアカウントは無効です。");

        admin.LastLoginAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return ServiceResult<AdminUser>.Ok(admin);
    }

    /// <summary>お問い合わせを受け付ける。</summary>
    public async Task<ServiceResult> SubmitInquiryAsync(Inquiry inquiry, CancellationToken ct = default)
    {
        db.Inquiries.Add(inquiry);
        await db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }
}
