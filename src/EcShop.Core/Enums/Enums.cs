namespace EcShop.Core.Enums;

/// <summary>注文ステータス。数値は画面表示順を兼ねる。</summary>
public enum OrderStatus
{
    /// <summary>受付（注文確定直後・未入金）</summary>
    Pending = 10,
    /// <summary>入金確認済</summary>
    Paid = 20,
    /// <summary>出荷準備中</summary>
    Preparing = 30,
    /// <summary>出荷済</summary>
    Shipped = 40,
    /// <summary>完了（お届け済）</summary>
    Completed = 50,
    /// <summary>キャンセル</summary>
    Cancelled = 90,
    /// <summary>返金済</summary>
    Refunded = 95,
}

/// <summary>在庫トランザクション種別。</summary>
public enum StockTransactionType
{
    /// <summary>入庫</summary>
    Receive = 1,
    /// <summary>出庫（注文引当）</summary>
    Ship = 2,
    /// <summary>返品・キャンセルによる戻し</summary>
    Return = 3,
    /// <summary>棚卸調整</summary>
    Adjust = 4,
}

/// <summary>ポイント増減種別。</summary>
public enum PointTransactionType
{
    /// <summary>購入付与</summary>
    Earn = 1,
    /// <summary>利用</summary>
    Use = 2,
    /// <summary>キャンセルによる返還</summary>
    Restore = 3,
    /// <summary>手動調整</summary>
    Adjust = 4,
}

/// <summary>クーポンの割引方式。</summary>
public enum DiscountType
{
    /// <summary>定額割引（円）</summary>
    FixedAmount = 1,
    /// <summary>定率割引（％）</summary>
    Percentage = 2,
}

/// <summary>レビューの公開状態。</summary>
public enum ReviewStatus
{
    /// <summary>承認待ち</summary>
    Pending = 0,
    /// <summary>公開</summary>
    Approved = 1,
    /// <summary>非公開（却下）</summary>
    Rejected = 2,
}

/// <summary>管理者の権限。</summary>
public enum AdminRole
{
    /// <summary>運用担当（受注・商品の更新まで）</summary>
    Staff = 1,
    /// <summary>管理者（マスタ・会員・集計を含む全操作）</summary>
    Administrator = 9,
}

/// <summary>商品一覧の並び替え。</summary>
public enum ProductSort
{
    /// <summary>おすすめ順</summary>
    Recommended = 0,
    /// <summary>新着順</summary>
    Newest = 1,
    /// <summary>価格が安い順</summary>
    PriceAsc = 2,
    /// <summary>価格が高い順</summary>
    PriceDesc = 3,
    /// <summary>評価が高い順</summary>
    RatingDesc = 4,
}
