using Microsoft.EntityFrameworkCore.Infrastructure;

namespace EcShop.Core.Data;

/// <summary>
/// SQL Server プロバイダの設定を 1 か所にまとめる。
/// アプリ・テスト・設計時ツールが同じ設定で動くようにして、
/// 「アプリでは失敗するがテストでは通る」といった食い違いを防ぐ。
/// </summary>
public static class EcShopDbOptions
{
    /// <summary>SQL Server プロバイダの共通設定。</summary>
    /// <param name="sql">プロバイダ設定のビルダー。</param>
    /// <remarks>
    /// 注文確定・キャンセルは明示的なトランザクションで一括処理しているため、
    /// 自動リトライ（EnableRetryOnFailure）は有効にしない。有効にすると EF Core が
    /// 「ユーザー起点のトランザクションは再試行できない」として実行を拒否する。
    /// </remarks>
    public static void Configure(SqlServerDbContextOptionsBuilder sql)
    {
        sql.CommandTimeout(60);
    }
}
