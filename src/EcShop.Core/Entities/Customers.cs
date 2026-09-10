using System.ComponentModel.DataAnnotations;
using EcShop.Core.Enums;

namespace EcShop.Core.Entities;

/// <summary>会員（購入者）。</summary>
public class Customer
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Email { get; set; } = "";

    /// <summary>PBKDF2(HMAC-SHA256) のハッシュ文字列。平文は保持しない。</summary>
    [Required, StringLength(200)]
    public string PasswordHash { get; set; } = "";

    [Required, StringLength(60)]
    public string Name { get; set; } = "";

    [StringLength(60)]
    public string? NameKana { get; set; }

    [StringLength(20)]
    public string? Phone { get; set; }

    [StringLength(8)]
    public string? PostalCode { get; set; }

    [StringLength(10)]
    public string? Prefecture { get; set; }

    [StringLength(60)]
    public string? City { get; set; }

    [StringLength(100)]
    public string? Address1 { get; set; }

    [StringLength(100)]
    public string? Address2 { get; set; }

    /// <summary>保有ポイント残高。1 ポイント＝1 円として決済に使える。</summary>
    public int PointBalance { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }

    public ICollection<CustomerAddress> Addresses { get; set; } = new List<CustomerAddress>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
    public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();
    public ICollection<PointTransaction> PointTransactions { get; set; } = new List<PointTransaction>();
}

/// <summary>お届け先住所（住所帳）。</summary>
public class CustomerAddress
{
    public int Id { get; set; }

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>「自宅」「勤務先」などの表示名。</summary>
    [Required, StringLength(30)]
    public string Label { get; set; } = "";

    [Required, StringLength(60)]
    public string RecipientName { get; set; } = "";

    [StringLength(20)]
    public string? Phone { get; set; }

    [Required, StringLength(8)]
    public string PostalCode { get; set; } = "";

    [Required, StringLength(10)]
    public string Prefecture { get; set; } = "";

    [Required, StringLength(60)]
    public string City { get; set; } = "";

    [Required, StringLength(100)]
    public string Address1 { get; set; } = "";

    [StringLength(100)]
    public string? Address2 { get; set; }

    public bool IsDefault { get; set; }

    /// <summary>1 行の住所表記。</summary>
    public string FullAddress => $"〒{PostalCode} {Prefecture}{City}{Address1} {Address2}".TrimEnd();
}

/// <summary>お気に入り登録。</summary>
public class Favorite
{
    public int Id { get; set; }

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>ポイント増減履歴。</summary>
public class PointTransaction
{
    public long Id { get; set; }

    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public PointTransactionType Type { get; set; }

    /// <summary>増減ポイント。付与は正、利用は負。</summary>
    public int Points { get; set; }

    public int BalanceAfter { get; set; }

    public int? OrderId { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>管理画面の利用者。</summary>
public class AdminUser
{
    public int Id { get; set; }

    [Required, StringLength(60)]
    public string LoginId { get; set; } = "";

    [Required, StringLength(200)]
    public string PasswordHash { get; set; } = "";

    [Required, StringLength(60)]
    public string Name { get; set; } = "";

    public AdminRole Role { get; set; } = AdminRole.Staff;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }
}
