using EcShop.Core.Common;
using EcShop.Core.Enums;

namespace EcShop.Tests;

/// <summary>注文ステータスの遷移規則の検証。</summary>
public class OrderWorkflowTests
{
    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Paid)]
    [InlineData(OrderStatus.Pending, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Paid, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Completed)]
    [InlineData(OrderStatus.Completed, OrderStatus.Refunded)]
    public void 許可された遷移は通る(OrderStatus from, OrderStatus to)
        => Assert.True(OrderWorkflow.CanTransition(from, to));

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Pending, OrderStatus.Completed)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Paid)]
    [InlineData(OrderStatus.Refunded, OrderStatus.Completed)]
    public void 許可されていない遷移は弾かれる(OrderStatus from, OrderStatus to)
        => Assert.False(OrderWorkflow.CanTransition(from, to));

    [Fact]
    public void キャンセルと返金は終端で次の遷移先を持たない()
    {
        Assert.Empty(OrderWorkflow.NextStatuses(OrderStatus.Cancelled));
        Assert.Empty(OrderWorkflow.NextStatuses(OrderStatus.Refunded));
    }

    [Fact]
    public void 出荷後はキャンセルできない()
    {
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderWorkflow.NextStatuses(OrderStatus.Shipped));
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Refunded, true)]
    [InlineData(OrderStatus.Shipped, false)]
    public void 在庫を戻す遷移が判定できる(OrderStatus to, bool expected)
        => Assert.Equal(expected, OrderWorkflow.RestoresStock(to));

    [Theory]
    [InlineData(OrderStatus.Paid, true)]
    [InlineData(OrderStatus.Completed, true)]
    [InlineData(OrderStatus.Pending, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Refunded, false)]
    public void 売上集計の対象が判定できる(OrderStatus status, bool expected)
        => Assert.Equal(expected, OrderWorkflow.CountsAsSales(status));

    [Fact]
    public void すべてのステータスに日本語名がある()
    {
        foreach (var status in Enum.GetValues<OrderStatus>())
        {
            var name = OrderWorkflow.DisplayName(status);
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.NotEqual(status.ToString(), name);
        }
    }
}

/// <summary>パスワードハッシュの検証。</summary>
public class PasswordHasherTests
{
    [Fact]
    public void 正しいパスワードは照合できる()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");
        Assert.True(PasswordHasher.Verify("Passw0rd!", hash));
    }

    [Fact]
    public void 誤ったパスワードは照合に失敗する()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");
        Assert.False(PasswordHasher.Verify("passw0rd!", hash));
        Assert.False(PasswordHasher.Verify("", hash));
    }

    [Fact]
    public void 同じパスワードでもハッシュ値は毎回変わる()
    {
        Assert.NotEqual(PasswordHasher.Hash("Passw0rd!"), PasswordHasher.Hash("Passw0rd!"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("PBKDF2$abc$def$ghi")]
    [InlineData("PBKDF2$1000$***$***")]
    public void 壊れたハッシュ文字列でも例外にならない(string? stored)
        => Assert.False(PasswordHasher.Verify("Passw0rd!", stored));

    [Fact]
    public void 平文をそのまま保持しない()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");
        Assert.DoesNotContain("Passw0rd!", hash, StringComparison.Ordinal);
        Assert.StartsWith("PBKDF2$", hash, StringComparison.Ordinal);
    }
}
