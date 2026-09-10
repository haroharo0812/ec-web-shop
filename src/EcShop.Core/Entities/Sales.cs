using System.ComponentModel.DataAnnotations;
using EcShop.Core.Enums;

namespace EcShop.Core.Entities;

/// <summary>買い物かご。未ログインでも Cookie のキーで保持し、ログイン時に会員のかごへ引き継ぐ。</summary>
public class Cart
{
    public int Id { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>未ログイン時の識別キー（Cookie 値）。</summary>
    [StringLength(64)]
    public string? SessionKey { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public ICollection<CartItem> Items { get; set; } = new List<CartItem>();
}

/// <summary>かごの明細。単価は表示・確定時に商品マスタから取り直す。</summary>
public class CartItem
{
    public int Id { get; set; }

    public int CartId { get; set; }
    public Cart? Cart { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int Quantity { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.Now;
}

/// <summary>配送方法マスタ。</summary>
public class ShippingMethod
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Code { get; set; } = "";

    [Required, StringLength(40)]
    public string Name { get; set; } = "";

    [StringLength(120)]
    public string? Description { get; set; }

    /// <summary>送料（税込）。</summary>
    public decimal Fee { get; set; }

    /// <summary>この金額（税込商品計）以上で送料無料。0 なら無料条件なし。</summary>
    public decimal FreeShippingThreshold { get; set; }

    /// <summary>お届けまでの標準日数。</summary>
    public int LeadDays { get; set; } = 3;

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>支払方法マスタ。</summary>
public class PaymentMethod
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Code { get; set; } = "";

    [Required, StringLength(40)]
    public string Name { get; set; } = "";

    [StringLength(120)]
    public string? Description { get; set; }

    /// <summary>決済手数料（税込）。代金引換・コンビニ払いなど。</summary>
    public decimal Fee { get; set; }

    /// <summary>決済方式。決済代行会社を呼ぶかどうかがこれで決まる。</summary>
    public PaymentType Type { get; set; } = PaymentType.BankTransfer;

    /// <summary>
    /// 利用する決済代行会社のコード。オンライン決済を行う方式でのみ設定する。
    /// 空の場合はサイト設定の既定の決済代行会社を使う。
    /// </summary>
    [StringLength(30)]
    public string? ProviderCode { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>決済代行会社を経由するオンライン決済か。</summary>
    public bool IsOnline => Type is PaymentType.CardOnline or PaymentType.ConvenienceStore;

    /// <summary>カード情報の入力が必要か。</summary>
    public bool RequiresCardInput => Type == PaymentType.CardOnline;
}

/// <summary>クーポン。</summary>
public class Coupon
{
    public int Id { get; set; }

    [Required, StringLength(30)]
    public string Code { get; set; } = "";

    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    public DiscountType DiscountType { get; set; }

    /// <summary>定額なら円、定率なら％の値。</summary>
    public decimal DiscountValue { get; set; }

    /// <summary>利用可能な最低注文金額（税抜商品計）。</summary>
    public decimal MinOrderAmount { get; set; }

    /// <summary>定率のときの割引上限額。0 なら上限なし。</summary>
    public decimal MaxDiscountAmount { get; set; }

    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }

    /// <summary>全体の利用可能回数。0 なら無制限。</summary>
    public int UsageLimit { get; set; }

    /// <summary>1 会員あたりの利用可能回数。0 なら無制限。</summary>
    public int PerCustomerLimit { get; set; } = 1;

    public int UsedCount { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<CouponRedemption> Redemptions { get; set; } = new List<CouponRedemption>();
}

/// <summary>クーポンの利用実績。</summary>
public class CouponRedemption
{
    public int Id { get; set; }

    public int CouponId { get; set; }
    public Coupon? Coupon { get; set; }

    public int CustomerId { get; set; }
    public int OrderId { get; set; }

    public decimal DiscountAmount { get; set; }

    public DateTime RedeemedAt { get; set; } = DateTime.Now;
}

/// <summary>注文（受注伝票）。金額は確定時のスナップショットを保持する。</summary>
public class Order
{
    public int Id { get; set; }

    /// <summary>注文番号。yyyyMMdd-連番 形式。</summary>
    [Required, StringLength(20)]
    public string OrderNo { get; set; } = "";

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    public DateTime OrderedAt { get; set; } = DateTime.Now;

    // --- お届け先（確定時点の値を保存する） ---
    [Required, StringLength(60)]
    public string ShipToName { get; set; } = "";
    [StringLength(20)]
    public string? ShipToPhone { get; set; }
    [Required, StringLength(8)]
    public string ShipToPostalCode { get; set; } = "";
    [Required, StringLength(10)]
    public string ShipToPrefecture { get; set; } = "";
    [Required, StringLength(60)]
    public string ShipToCity { get; set; } = "";
    [Required, StringLength(100)]
    public string ShipToAddress1 { get; set; } = "";
    [StringLength(100)]
    public string? ShipToAddress2 { get; set; }

    // --- 配送・支払 ---
    public int ShippingMethodId { get; set; }
    public ShippingMethod? ShippingMethod { get; set; }
    [StringLength(40)]
    public string ShippingMethodName { get; set; } = "";
    public decimal ShippingFee { get; set; }

    public int PaymentMethodId { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    [StringLength(40)]
    public string PaymentMethodName { get; set; } = "";
    public decimal PaymentFee { get; set; }

    /// <summary>希望お届け日。</summary>
    public DateTime? DesiredDeliveryDate { get; set; }

    // --- 金額 ---
    /// <summary>商品計（税抜）。</summary>
    public decimal SubtotalExcludingTax { get; set; }
    /// <summary>クーポン割引額（税抜ベース）。</summary>
    public decimal CouponDiscount { get; set; }
    public int? CouponId { get; set; }
    [StringLength(30)]
    public string? CouponCode { get; set; }
    /// <summary>消費税額（8％分）。</summary>
    public decimal Tax8 { get; set; }
    /// <summary>消費税額（10％分）。</summary>
    public decimal Tax10 { get; set; }
    /// <summary>利用ポイント（1 ポイント＝1 円）。</summary>
    public int PointsUsed { get; set; }
    /// <summary>請求金額。</summary>
    public decimal GrandTotal { get; set; }
    /// <summary>今回付与するポイント。</summary>
    public int PointsEarned { get; set; }

    [StringLength(500)]
    public string? CustomerNote { get; set; }

    [StringLength(500)]
    public string? AdminNote { get; set; }

    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    [StringLength(40)]
    public string? TrackingNo { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    [StringLength(200)]
    public string? CancelReason { get; set; }

    public byte[]? RowVersion { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public ICollection<OrderStatusHistory> Histories { get; set; } = new List<OrderStatusHistory>();

    /// <summary>この注文の決済。オフライン決済でも 1 件作成する。</summary>
    public Payment? Payment { get; set; }

    /// <summary>消費税の合計。</summary>
    public decimal TaxTotal => Tax8 + Tax10;

    /// <summary>ポイント利用前の合計（税込・送料/手数料込）。</summary>
    public decimal TotalBeforePoints =>
        SubtotalExcludingTax - CouponDiscount + TaxTotal + ShippingFee + PaymentFee;

    /// <summary>出荷前でキャンセル可能か。</summary>
    public bool IsCancellable => Status is OrderStatus.Pending or OrderStatus.Paid or OrderStatus.Preparing;

    /// <summary>お届け先の 1 行表記。</summary>
    public string ShipToFullAddress =>
        $"〒{ShipToPostalCode} {ShipToPrefecture}{ShipToCity}{ShipToAddress1} {ShipToAddress2}".TrimEnd();
}

/// <summary>注文明細。商品名・単価は確定時のスナップショット。</summary>
public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    [Required, StringLength(30)]
    public string ProductCode { get; set; } = "";

    [Required, StringLength(120)]
    public string ProductName { get; set; } = "";

    [StringLength(200)]
    public string? ImageUrl { get; set; }

    /// <summary>税抜単価（確定時）。</summary>
    public decimal UnitPrice { get; set; }

    public decimal TaxRate { get; set; }

    public int Quantity { get; set; }

    /// <summary>明細金額（税抜）。</summary>
    public decimal LineAmountExcludingTax { get; set; }
}

/// <summary>注文ステータスの遷移履歴。</summary>
public class OrderStatusHistory
{
    public long Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }

    [StringLength(60)]
    public string ChangedBy { get; set; } = "system";

    [StringLength(200)]
    public string? Note { get; set; }

    public DateTime ChangedAt { get; set; } = DateTime.Now;
}

/// <summary>お問い合わせ。</summary>
public class Inquiry
{
    public int Id { get; set; }

    public int? CustomerId { get; set; }

    [Required, StringLength(60)]
    public string Name { get; set; } = "";

    [Required, StringLength(120)]
    public string Email { get; set; } = "";

    [Required, StringLength(120)]
    public string Subject { get; set; } = "";

    [Required, StringLength(2000)]
    public string Body { get; set; } = "";

    public bool IsHandled { get; set; }

    [StringLength(2000)]
    public string? ReplyNote { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>アプリ設定（キー・バリュー）。ポイント付与率などを保持する。</summary>
public class AppSetting
{
    [Key, StringLength(60)]
    public string Key { get; set; } = "";

    [Required, StringLength(200)]
    public string Value { get; set; } = "";

    [StringLength(200)]
    public string? Description { get; set; }
}
