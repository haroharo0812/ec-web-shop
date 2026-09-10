using System.ComponentModel.DataAnnotations;
using EcShop.Core.Enums;

namespace EcShop.Core.Entities;

/// <summary>商品カテゴリ。1 階層の親子関係を持つ。</summary>
public class Category
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Code { get; set; } = "";

    [Required, StringLength(60)]
    public string Name { get; set; } = "";

    /// <summary>親カテゴリ。null なら大分類。</summary>
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<Category> Children { get; set; } = new List<Category>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

/// <summary>販売商品。価格は税抜で保持し、税率は商品ごとに持つ（軽減税率対応）。</summary>
public class Product
{
    public int Id { get; set; }

    /// <summary>商品コード（SKU）。</summary>
    [Required, StringLength(30)]
    public string Code { get; set; } = "";

    [Required, StringLength(120)]
    public string Name { get; set; } = "";

    [StringLength(200)]
    public string? ShortDescription { get; set; }

    public string? Description { get; set; }

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    [StringLength(60)]
    public string? Maker { get; set; }

    /// <summary>税抜販売単価。</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>参考価格（定価）。UnitPrice より大きい場合のみ画面に打ち消し表示する。</summary>
    public decimal? ListPrice { get; set; }

    /// <summary>消費税率。0.10（標準）／0.08（軽減）。</summary>
    public decimal TaxRate { get; set; } = 0.10m;

    /// <summary>在庫数。注文確定時に引き当てる。</summary>
    public int StockQty { get; set; }

    /// <summary>在庫僅少とみなす閾値。管理ダッシュボードの警告に使う。</summary>
    public int SafetyStockQty { get; set; } = 5;

    /// <summary>1 回の注文で購入できる上限数。</summary>
    public int MaxOrderQty { get; set; } = 10;

    public bool IsPublished { get; set; } = true;

    /// <summary>おすすめ表示（トップページの特集枠）。</summary>
    public bool IsFeatured { get; set; }

    /// <summary>商品画像。/images/products/xxx.svg 形式のアプリ内相対パス。</summary>
    [StringLength(200)]
    public string? ImageUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    /// <summary>同時更新検知用。</summary>
    public byte[]? RowVersion { get; set; }

    public ICollection<Review> Reviews { get; set; } = new List<Review>();
    public ICollection<StockTransaction> StockTransactions { get; set; } = new List<StockTransaction>();

    /// <summary>税込単価（表示用）。円未満は切り捨て。</summary>
    public decimal PriceIncludingTax => Math.Floor(UnitPrice * (1 + TaxRate));

    /// <summary>在庫僅少かどうか。</summary>
    public bool IsLowStock => StockQty > 0 && StockQty <= SafetyStockQty;
}

/// <summary>在庫の増減履歴。棚卸・入庫・出荷の追跡に使う。</summary>
public class StockTransaction
{
    public long Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public StockTransactionType Type { get; set; }

    /// <summary>増減数。入庫・戻しは正、出庫は負で記録する。</summary>
    public int Quantity { get; set; }

    /// <summary>この記録の適用後在庫数。</summary>
    public int BalanceAfter { get; set; }

    /// <summary>関連注文（あれば）。</summary>
    public int? OrderId { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }

    [StringLength(60)]
    public string CreatedBy { get; set; } = "system";

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>商品レビュー。管理側で承認したものだけ公開する。</summary>
public class Review
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>1〜5 の評価。</summary>
    public int Rating { get; set; }

    [Required, StringLength(80)]
    public string Title { get; set; } = "";

    [Required, StringLength(1000)]
    public string Body { get; set; } = "";

    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
