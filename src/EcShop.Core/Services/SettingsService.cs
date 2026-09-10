using EcShop.Core.Data;
using EcShop.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Services;

/// <summary>AppSettings テーブルの設定値を読み書きする。値は 1 リクエスト内でキャッシュする。</summary>
public class SettingsService(EcShopDbContext db)
{
    /// <summary>ポイント付与率のキー。</summary>
    public const string KeyPointEarnRate = "PointEarnRate";
    /// <summary>ショップ名のキー。</summary>
    public const string KeySiteName = "SiteName";
    /// <summary>会員登録時の初回ボーナスポイントのキー。</summary>
    public const string KeySignupBonusPoints = "SignupBonusPoints";
    /// <summary>レビュー投稿の自動承認フラグのキー。</summary>
    public const string KeyAutoApproveReview = "AutoApproveReview";
    /// <summary>お問い合わせ窓口のキー。</summary>
    public const string KeyContactEmail = "ContactEmail";

    private Dictionary<string, string>? _cache;

    private async Task<Dictionary<string, string>> LoadAsync(CancellationToken ct = default)
        => _cache ??= await db.AppSettings.AsNoTracking()
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);

    /// <summary>文字列の設定値を取得する。</summary>
    public async Task<string> GetStringAsync(string key, string fallback, CancellationToken ct = default)
    {
        var map = await LoadAsync(ct);
        return map.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;
    }

    /// <summary>数値（decimal）の設定値を取得する。</summary>
    public async Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken ct = default)
    {
        var raw = await GetStringAsync(key, "", ct);
        return decimal.TryParse(raw, out var v) ? v : fallback;
    }

    /// <summary>整数の設定値を取得する。</summary>
    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default)
    {
        var raw = await GetStringAsync(key, "", ct);
        return int.TryParse(raw, out var v) ? v : fallback;
    }

    /// <summary>真偽値の設定値を取得する。</summary>
    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default)
    {
        var raw = await GetStringAsync(key, "", ct);
        return bool.TryParse(raw, out var v) ? v : fallback;
    }

    /// <summary>ポイント付与率（0.01 = 1％）。</summary>
    public Task<decimal> GetPointEarnRateAsync(CancellationToken ct = default)
        => GetDecimalAsync(KeyPointEarnRate, 0.01m, ct);

    /// <summary>全設定を一覧で取得する（管理画面用）。</summary>
    public Task<List<AppSetting>> ListAsync(CancellationToken ct = default)
        => db.AppSettings.AsNoTracking().OrderBy(s => s.Key).ToListAsync(ct);

    /// <summary>設定値を保存する。</summary>
    public async Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        var entity = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entity is null)
        {
            db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        }
        else
        {
            entity.Value = value;
        }
        await db.SaveChangesAsync(ct);
        _cache = null;
    }
}
