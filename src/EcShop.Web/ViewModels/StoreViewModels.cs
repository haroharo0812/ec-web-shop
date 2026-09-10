using System.ComponentModel.DataAnnotations;
using EcShop.Core.Common;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using EcShop.Core.Services;

namespace EcShop.Web.ViewModels;

/// <summary>商品カード（一覧の 1 枚）の表示情報。</summary>
public sealed class ProductCardViewModel
{
    /// <summary>商品。</summary>
    public required Product Product { get; init; }
    /// <summary>平均評価。</summary>
    public double AverageRating { get; init; }
    /// <summary>レビュー件数。</summary>
    public int ReviewCount { get; init; }
    /// <summary>カート投入後に戻る URL。</summary>
    public string? ReturnUrl { get; init; }

    /// <summary>一覧用のデータからカードの表示情報を作る。</summary>
    public static ProductCardViewModel From(ProductListItem item, string? returnUrl = null) => new()
    {
        Product = item.Product,
        AverageRating = item.AverageRating,
        ReviewCount = item.ReviewCount,
        ReturnUrl = returnUrl,
    };

    /// <summary>商品エンティティだけからカードの表示情報を作る。</summary>
    public static ProductCardViewModel From(Product product, string? returnUrl = null) => new()
    {
        Product = product,
        ReturnUrl = returnUrl,
    };
}

/// <summary>トップページ。</summary>
public sealed class HomeViewModel
{
    /// <summary>おすすめ商品。</summary>
    public List<Product> Featured { get; init; } = [];
    /// <summary>新着商品。</summary>
    public List<Product> NewArrivals { get; init; } = [];
    /// <summary>売れ筋商品。</summary>
    public List<Product> BestSellers { get; init; } = [];
    /// <summary>利用可能なクーポン。</summary>
    public List<Coupon> Coupons { get; init; } = [];
    /// <summary>送料無料になる金額。</summary>
    public decimal FreeShippingThreshold { get; init; }
    /// <summary>ポイント付与率。</summary>
    public decimal PointEarnRate { get; init; }
}

/// <summary>商品一覧。</summary>
public sealed class ProductListViewModel
{
    /// <summary>検索結果。</summary>
    public PagedResult<ProductListItem> Result { get; init; } = PagedResult<ProductListItem>.Empty();
    /// <summary>カテゴリツリー。</summary>
    public List<Category> Categories { get; init; } = [];
    /// <summary>選択中のカテゴリ。</summary>
    public Category? SelectedCategory { get; init; }
    /// <summary>検索キーワード。</summary>
    public string? Keyword { get; init; }
    /// <summary>下限価格。</summary>
    public decimal? MinPrice { get; init; }
    /// <summary>上限価格。</summary>
    public decimal? MaxPrice { get; init; }
    /// <summary>在庫ありのみ。</summary>
    public bool InStockOnly { get; init; }
    /// <summary>並び替え。</summary>
    public ProductSort Sort { get; init; }
}

/// <summary>商品詳細。</summary>
public sealed class ProductDetailViewModel
{
    /// <summary>商品。</summary>
    public required Product Product { get; init; }
    /// <summary>公開済みレビュー。</summary>
    public List<Review> Reviews { get; init; } = [];
    /// <summary>平均評価。</summary>
    public double AverageRating { get; init; }
    /// <summary>レビュー件数。</summary>
    public int ReviewCount { get; init; }
    /// <summary>同じカテゴリの関連商品。</summary>
    public List<Product> Related { get; init; } = [];
    /// <summary>お気に入り登録済みか。</summary>
    public bool IsFavorite { get; init; }
    /// <summary>この会員がレビューを書けるか（購入済みかつ未投稿）。</summary>
    public bool CanReview { get; init; }
    /// <summary>ログイン済みか。</summary>
    public bool IsLoggedIn { get; init; }
    /// <summary>送料無料になる金額。</summary>
    public decimal FreeShippingThreshold { get; init; }
    /// <summary>ポイント付与率。</summary>
    public decimal PointEarnRate { get; init; }
    /// <summary>パンくず用の親カテゴリ。</summary>
    public Category? ParentCategory { get; init; }
}

/// <summary>カート画面。</summary>
public sealed class CartViewModel
{
    /// <summary>見積り結果。</summary>
    public required CheckoutQuote Quote { get; init; }
    /// <summary>ログイン済みか。</summary>
    public bool IsLoggedIn { get; init; }
    /// <summary>基準となる配送方法（送料無料までの目安表示に使う）。</summary>
    public ShippingMethod? DefaultShipping { get; init; }
}

/// <summary>注文手続き（お届け先・配送・支払の入力）。</summary>
public sealed class CheckoutViewModel
{
    /// <summary>見積り結果。</summary>
    public required CheckoutQuote Quote { get; init; }
    /// <summary>住所帳。</summary>
    public List<CustomerAddress> Addresses { get; init; } = [];
    /// <summary>選択可能な配送方法。</summary>
    public List<ShippingMethod> ShippingMethods { get; init; } = [];
    /// <summary>選択可能な支払方法。</summary>
    public List<PaymentMethod> PaymentMethods { get; init; } = [];
    /// <summary>入力内容。</summary>
    public CheckoutForm Form { get; set; } = new();
    /// <summary>会員のポイント残高。</summary>
    public int PointBalance { get; init; }
    /// <summary>確認画面（入力内容の確認）かどうか。</summary>
    public bool IsConfirm { get; init; }
}

/// <summary>注文手続きの入力値。</summary>
public sealed class CheckoutForm
{
    /// <summary>住所帳から選んだお届け先 ID。0 なら手入力。</summary>
    public int AddressId { get; set; }

    /// <summary>お届け先氏名。</summary>
    [Required(ErrorMessage = "お届け先の氏名を入力してください。"), StringLength(60)]
    public string ShipToName { get; set; } = "";

    /// <summary>電話番号。</summary>
    [StringLength(20)]
    public string? ShipToPhone { get; set; }

    /// <summary>郵便番号（ハイフンなし 7 桁）。</summary>
    [Required(ErrorMessage = "郵便番号を入力してください。"), StringLength(8)]
    public string ShipToPostalCode { get; set; } = "";

    /// <summary>都道府県。</summary>
    [Required(ErrorMessage = "都道府県を選択してください。"), StringLength(10)]
    public string ShipToPrefecture { get; set; } = "";

    /// <summary>市区町村。</summary>
    [Required(ErrorMessage = "市区町村を入力してください。"), StringLength(60)]
    public string ShipToCity { get; set; } = "";

    /// <summary>番地。</summary>
    [Required(ErrorMessage = "番地を入力してください。"), StringLength(100)]
    public string ShipToAddress1 { get; set; } = "";

    /// <summary>建物名など。</summary>
    [StringLength(100)]
    public string? ShipToAddress2 { get; set; }

    /// <summary>配送方法 ID。</summary>
    [Range(1, int.MaxValue, ErrorMessage = "配送方法を選択してください。")]
    public int ShippingMethodId { get; set; }

    /// <summary>支払方法 ID。</summary>
    [Range(1, int.MaxValue, ErrorMessage = "支払方法を選択してください。")]
    public int PaymentMethodId { get; set; }

    /// <summary>希望お届け日。</summary>
    public DateTime? DesiredDeliveryDate { get; set; }

    /// <summary>クーポンコード。</summary>
    [StringLength(30)]
    public string? CouponCode { get; set; }

    /// <summary>利用ポイント。</summary>
    [Range(0, int.MaxValue, ErrorMessage = "利用ポイントは 0 以上で入力してください。")]
    public int PointsUsed { get; set; }

    /// <summary>備考。</summary>
    [StringLength(500)]
    public string? CustomerNote { get; set; }

    // --- カード情報（オンラインカード決済のときだけ、確認画面で入力する） ---
    // 必須指定は付けない。支払方法に応じて注文確定時に検査する。
    // 入力された値は決済代行会社へ送るだけで、データベースにもログにも残さない。

    /// <summary>カード番号。</summary>
    [StringLength(25)]
    public string? CardNumber { get; set; }

    /// <summary>有効期限（月）。</summary>
    public int? CardExpiryMonth { get; set; }

    /// <summary>有効期限（年・西暦 4 桁）。</summary>
    public int? CardExpiryYear { get; set; }

    /// <summary>セキュリティコード。</summary>
    [StringLength(4)]
    public string? CardSecurityCode { get; set; }

    /// <summary>カード名義人。</summary>
    [StringLength(60)]
    public string? CardHolderName { get; set; }

    /// <summary>カード情報が入力されているか。</summary>
    public bool HasCardInput => !string.IsNullOrWhiteSpace(CardNumber);
}

/// <summary>ログイン。</summary>
public sealed class LoginViewModel
{
    /// <summary>メールアドレス。</summary>
    [Required(ErrorMessage = "メールアドレスを入力してください。"), EmailAddress(ErrorMessage = "メールアドレスの形式が正しくありません。")]
    public string Email { get; set; } = "";

    /// <summary>パスワード。</summary>
    [Required(ErrorMessage = "パスワードを入力してください。")]
    public string Password { get; set; } = "";

    /// <summary>ログイン後の遷移先。</summary>
    public string? ReturnUrl { get; set; }
}

/// <summary>会員登録。</summary>
public sealed class RegisterViewModel
{
    /// <summary>メールアドレス。</summary>
    [Required(ErrorMessage = "メールアドレスを入力してください。"), EmailAddress(ErrorMessage = "メールアドレスの形式が正しくありません。"), StringLength(120)]
    public string Email { get; set; } = "";

    /// <summary>パスワード。</summary>
    [Required(ErrorMessage = "パスワードを入力してください。"), StringLength(100, MinimumLength = 8, ErrorMessage = "パスワードは 8 文字以上で設定してください。")]
    public string Password { get; set; } = "";

    /// <summary>パスワード（確認）。</summary>
    [Required(ErrorMessage = "確認用パスワードを入力してください。"), Compare(nameof(Password), ErrorMessage = "パスワードが一致しません。")]
    public string PasswordConfirm { get; set; } = "";

    /// <summary>氏名。</summary>
    [Required(ErrorMessage = "氏名を入力してください。"), StringLength(60)]
    public string Name { get; set; } = "";

    /// <summary>フリガナ。</summary>
    [StringLength(60)]
    public string? NameKana { get; set; }

    /// <summary>電話番号。</summary>
    [StringLength(20)]
    public string? Phone { get; set; }

    /// <summary>郵便番号。</summary>
    [StringLength(8)]
    public string? PostalCode { get; set; }

    /// <summary>都道府県。</summary>
    [StringLength(10)]
    public string? Prefecture { get; set; }

    /// <summary>市区町村。</summary>
    [StringLength(60)]
    public string? City { get; set; }

    /// <summary>番地。</summary>
    [StringLength(100)]
    public string? Address1 { get; set; }

    /// <summary>建物名など。</summary>
    [StringLength(100)]
    public string? Address2 { get; set; }

    /// <summary>利用規約への同意。</summary>
    [Range(typeof(bool), "true", "true", ErrorMessage = "利用規約への同意が必要です。")]
    public bool AgreeTerms { get; set; }
}

/// <summary>パスワード変更。</summary>
public sealed class ChangePasswordViewModel
{
    /// <summary>現在のパスワード。</summary>
    [Required(ErrorMessage = "現在のパスワードを入力してください。")]
    public string CurrentPassword { get; set; } = "";

    /// <summary>新しいパスワード。</summary>
    [Required(ErrorMessage = "新しいパスワードを入力してください。"), StringLength(100, MinimumLength = 8, ErrorMessage = "パスワードは 8 文字以上で設定してください。")]
    public string NewPassword { get; set; } = "";

    /// <summary>新しいパスワード（確認）。</summary>
    [Required(ErrorMessage = "確認用パスワードを入力してください。"), Compare(nameof(NewPassword), ErrorMessage = "パスワードが一致しません。")]
    public string NewPasswordConfirm { get; set; } = "";
}

/// <summary>マイページのトップ。</summary>
public sealed class MyPageViewModel
{
    /// <summary>会員。</summary>
    public required Customer Customer { get; init; }
    /// <summary>直近の注文。</summary>
    public List<Order> RecentOrders { get; init; } = [];
    /// <summary>お気に入り件数。</summary>
    public int FavoriteCount { get; init; }
    /// <summary>登録済みお届け先件数。</summary>
    public int AddressCount { get; init; }
    /// <summary>累計購入金額。</summary>
    public decimal LifetimeAmount { get; init; }
    /// <summary>注文件数。</summary>
    public int OrderCount { get; init; }
}

/// <summary>お問い合わせフォーム。</summary>
public sealed class ContactViewModel
{
    /// <summary>お名前。</summary>
    [Required(ErrorMessage = "お名前を入力してください。"), StringLength(60)]
    public string Name { get; set; } = "";

    /// <summary>メールアドレス。</summary>
    [Required(ErrorMessage = "メールアドレスを入力してください。"), EmailAddress(ErrorMessage = "メールアドレスの形式が正しくありません。"), StringLength(120)]
    public string Email { get; set; } = "";

    /// <summary>件名。</summary>
    [Required(ErrorMessage = "件名を入力してください。"), StringLength(120)]
    public string Subject { get; set; } = "";

    /// <summary>お問い合わせ内容。</summary>
    [Required(ErrorMessage = "お問い合わせ内容を入力してください。"), StringLength(2000)]
    public string Body { get; set; } = "";
}

/// <summary>レビュー投稿。</summary>
public sealed class ReviewFormViewModel
{
    /// <summary>商品 ID。</summary>
    public int ProductId { get; set; }

    /// <summary>評価（1〜5）。</summary>
    [Range(1, 5, ErrorMessage = "評価を選択してください。")]
    public int Rating { get; set; } = 5;

    /// <summary>タイトル。</summary>
    [Required(ErrorMessage = "タイトルを入力してください。"), StringLength(80)]
    public string Title { get; set; } = "";

    /// <summary>本文。</summary>
    [Required(ErrorMessage = "レビュー内容を入力してください。"), StringLength(1000)]
    public string Body { get; set; } = "";
}

/// <summary>都道府県の選択肢。</summary>
public static class Prefectures
{
    /// <summary>47 都道府県。</summary>
    public static readonly string[] All =
    [
        "北海道", "青森県", "岩手県", "宮城県", "秋田県", "山形県", "福島県",
        "茨城県", "栃木県", "群馬県", "埼玉県", "千葉県", "東京都", "神奈川県",
        "新潟県", "富山県", "石川県", "福井県", "山梨県", "長野県",
        "岐阜県", "静岡県", "愛知県", "三重県",
        "滋賀県", "京都府", "大阪府", "兵庫県", "奈良県", "和歌山県",
        "鳥取県", "島根県", "岡山県", "広島県", "山口県",
        "徳島県", "香川県", "愛媛県", "高知県",
        "福岡県", "佐賀県", "長崎県", "熊本県", "大分県", "宮崎県", "鹿児島県", "沖縄県",
    ];
}

/// <summary>ページャーの表示情報。</summary>
public sealed class PagerViewModel
{
    /// <summary>現在のページ。</summary>
    public int Page { get; init; }
    /// <summary>総ページ数。</summary>
    public int TotalPages { get; init; }
    /// <summary>全体の件数。</summary>
    public int TotalCount { get; init; }

    /// <summary>ページング済み結果からページャー情報を作る。</summary>
    public static PagerViewModel From<T>(PagedResult<T> result)
        => new() { Page = result.Page, TotalPages = result.TotalPages, TotalCount = result.TotalCount };
}
