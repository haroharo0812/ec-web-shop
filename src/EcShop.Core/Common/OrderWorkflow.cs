using EcShop.Core.Enums;

namespace EcShop.Core.Common;

/// <summary>注文ステータスの遷移規則。管理画面のボタン表示と更新処理が同じ規則を参照する。</summary>
public static class OrderWorkflow
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Allowed = new()
    {
        [OrderStatus.Pending] = [OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.Preparing, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Preparing] = [OrderStatus.Shipped, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Shipped] = [OrderStatus.Completed, OrderStatus.Refunded],
        [OrderStatus.Completed] = [OrderStatus.Refunded],
        [OrderStatus.Cancelled] = [],
        [OrderStatus.Refunded] = [],
    };

    /// <summary>現在のステータスから遷移できる次のステータス。</summary>
    public static IReadOnlyList<OrderStatus> NextStatuses(OrderStatus current) =>
        Allowed.TryGetValue(current, out var next) ? next : [];

    /// <summary>その遷移が許可されているか。</summary>
    public static bool CanTransition(OrderStatus from, OrderStatus to) =>
        NextStatuses(from).Contains(to);

    /// <summary>在庫を戻す必要がある遷移か（キャンセル・返金）。</summary>
    public static bool RestoresStock(OrderStatus to) =>
        to is OrderStatus.Cancelled or OrderStatus.Refunded;

    /// <summary>日本語表示名。</summary>
    public static string DisplayName(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "受付",
        OrderStatus.Paid => "入金確認済",
        OrderStatus.Preparing => "出荷準備中",
        OrderStatus.Shipped => "出荷済",
        OrderStatus.Completed => "完了",
        OrderStatus.Cancelled => "キャンセル",
        OrderStatus.Refunded => "返金済",
        _ => status.ToString(),
    };

    /// <summary>画面のバッジ色に使う CSS クラス名の接尾辞。</summary>
    public static string BadgeClass(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "badge-pending",
        OrderStatus.Paid => "badge-paid",
        OrderStatus.Preparing => "badge-preparing",
        OrderStatus.Shipped => "badge-shipped",
        OrderStatus.Completed => "badge-completed",
        OrderStatus.Cancelled => "badge-cancelled",
        OrderStatus.Refunded => "badge-refunded",
        _ => "badge-pending",
    };

    /// <summary>売上として集計する対象のステータス。</summary>
    public static bool CountsAsSales(OrderStatus status) =>
        status is OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.Shipped or OrderStatus.Completed;
}
