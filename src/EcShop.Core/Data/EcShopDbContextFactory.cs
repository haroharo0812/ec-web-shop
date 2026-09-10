using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EcShop.Core.Data;

/// <summary>
/// dotnet ef コマンド（マイグレーションの作成・スクリプト出力）から使う設計時ファクトリ。
/// アプリの実行時にはこの型は使われない。
/// </summary>
public class EcShopDbContextFactory : IDesignTimeDbContextFactory<EcShopDbContext>
{
    /// <summary>専用の LocalDB インスタンスに接続する既定の接続文字列。</summary>
    public const string DesignTimeConnectionString =
        @"Server=(localdb)\EcShop;Database=EcShopDb;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

    /// <inheritdoc />
    public EcShopDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EcShopDbContext>()
            .UseSqlServer(Environment.GetEnvironmentVariable("ECSHOP_CONNECTION") ?? DesignTimeConnectionString, EcShopDbOptions.Configure)
            .Options;
        return new EcShopDbContext(options);
    }
}
