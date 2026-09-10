using System.ComponentModel.DataAnnotations;
using EcShop.Core.Enums;

namespace EcShop.Core.Entities;

/// <summary>
/// 注文 1 件に対する決済。決済代行会社（PSP）とのやり取りの結果を保持する。
/// カード番号そのものは保存せず、ブランドと下 4 桁だけを残す。
/// </summary>
public class Payment
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    /// <summary>決済方式。</summary>
    public PaymentType Type { get; set; }

    /// <summary>決済代行会社のコード。オフライン決済の場合は null。</summary>
    [StringLength(30)]
    public string? ProviderCode { get; set; }

    /// <summary>決済代行会社側の決済 ID。返金・取消のときにこの ID を使う。</summary>
    [StringLength(80)]
    public string? ProviderPaymentId { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    /// <summary>請求金額。</summary>
    public decimal Amount { get; set; }

    /// <summary>売上確定済みの金額。</summary>
    public decimal CapturedAmount { get; set; }

    /// <summary>返金済みの金額。</summary>
    public decimal RefundedAmount { get; set; }

    /// <summary>通貨。本システムは日本円のみ。</summary>
    [Required, StringLength(3)]
    public string Currency { get; set; } = "JPY";

    /// <summary>与信要求の冪等キー。同じキーでの二重要求は決済代行会社側で同じ結果を返す。</summary>
    [StringLength(64)]
    public string? IdempotencyKey { get; set; }

    /// <summary>カードブランド（VISA など）。</summary>
    [StringLength(20)]
    public string? CardBrand { get; set; }

    /// <summary>カード番号の下 4 桁。</summary>
    [StringLength(4)]
    public string? CardLast4 { get; set; }

    /// <summary>3-D セキュアなど、購入者を遷移させる先の URL。</summary>
    [StringLength(300)]
    public string? ActionUrl { get; set; }

    /// <summary>追加認証用のワンタイムトークン。認証が終われば消す。</summary>
    [StringLength(64)]
    public string? ActionToken { get; set; }

    /// <summary>コンビニ払いの払込票番号。</summary>
    [StringLength(40)]
    public string? PaymentSlipNo { get; set; }

    /// <summary>コンビニ払いの支払先（店名）。</summary>
    [StringLength(40)]
    public string? PaymentSlipStore { get; set; }

    /// <summary>与信期限または払込期限。</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>失敗時のコード（card_declined など）。</summary>
    [StringLength(40)]
    public string? FailureCode { get; set; }

    /// <summary>失敗時の日本語メッセージ。</summary>
    [StringLength(200)]
    public string? FailureMessage { get; set; }

    public DateTime? AuthorizedAt { get; set; }
    public DateTime? CapturedAt { get; set; }
    public DateTime? RefundedAt { get; set; }
    public DateTime? VoidedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    /// <summary>同時更新検知用。</summary>
    public byte[]? RowVersion { get; set; }

    public ICollection<PaymentTransaction> Transactions { get; set; } = new List<PaymentTransaction>();

    /// <summary>返金可能な残額。</summary>
    public decimal RefundableAmount => CapturedAmount - RefundedAmount;

    /// <summary>売上確定できる状態か。</summary>
    public bool CanCapture => Status == PaymentStatus.Authorized;

    /// <summary>与信取消できる状態か。</summary>
    public bool CanVoid => Status == PaymentStatus.Authorized;

    /// <summary>返金できる状態か。</summary>
    public bool CanRefund => Status is PaymentStatus.Captured or PaymentStatus.PartiallyRefunded
                             && RefundableAmount > 0;

    /// <summary>購入者の操作（3-D セキュア認証など）を待っているか。</summary>
    public bool NeedsCustomerAction => Status == PaymentStatus.RequiresAction && !string.IsNullOrEmpty(ActionUrl);

    /// <summary>カードの表示用文字列。</summary>
    public string? MaskedCard => CardLast4 is null ? null : $"{CardBrand} **** **** **** {CardLast4}";
}

/// <summary>決済代行会社とのやり取り 1 回分の記録。障害調査のために要求・応答も残す。</summary>
public class PaymentTransaction
{
    public long Id { get; set; }

    public int PaymentId { get; set; }
    public Payment? Payment { get; set; }

    public PaymentTransactionType Type { get; set; }

    /// <summary>この操作の対象金額。</summary>
    public decimal Amount { get; set; }

    /// <summary>成功したか。</summary>
    public bool Succeeded { get; set; }

    /// <summary>決済代行会社側の取引 ID。</summary>
    [StringLength(80)]
    public string? ProviderTransactionId { get; set; }

    /// <summary>結果コード。</summary>
    [StringLength(40)]
    public string? ResultCode { get; set; }

    /// <summary>結果メッセージ。</summary>
    [StringLength(200)]
    public string? Message { get; set; }

    /// <summary>送信内容（カード番号などの秘匿情報はマスクして保存する）。</summary>
    [StringLength(2000)]
    public string? RequestJson { get; set; }

    /// <summary>受信内容。</summary>
    [StringLength(2000)]
    public string? ResponseJson { get; set; }

    /// <summary>操作者。購入者の操作なら会員メール、管理者の操作なら管理者名。</summary>
    [StringLength(60)]
    public string CreatedBy { get; set; } = "system";

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// 決済代行会社から受信した通知（Webhook）。
/// 同じ通知が複数回届いても二重処理しないよう、通知 ID で一意にする。
/// </summary>
public class PaymentWebhookEvent
{
    public long Id { get; set; }

    [Required, StringLength(30)]
    public string ProviderCode { get; set; } = "";

    /// <summary>決済代行会社が採番した通知 ID。</summary>
    [Required, StringLength(80)]
    public string EventId { get; set; } = "";

    /// <summary>通知の種類（payment.captured など）。</summary>
    [Required, StringLength(60)]
    public string EventType { get; set; } = "";

    /// <summary>受信した本文。</summary>
    [StringLength(2000)]
    public string? PayloadJson { get; set; }

    /// <summary>署名検証の結果。</summary>
    public bool SignatureValid { get; set; }

    /// <summary>処理結果の説明。</summary>
    [StringLength(200)]
    public string? Result { get; set; }

    /// <summary>処理できたか。</summary>
    public bool Processed { get; set; }

    /// <summary>関連する決済。</summary>
    public int? PaymentId { get; set; }

    public DateTime ReceivedAt { get; set; } = DateTime.Now;
    public DateTime? ProcessedAt { get; set; }
}

/// <summary>
/// 疑似決済会社（サンドボックス）側の台帳。
/// 本番環境では決済代行会社のシステム内にあるデータで、本システムが直接触れるものではない。
/// ローカルで決済連携を動かすために、同じデータベース内に切り離して保持している。
/// </summary>
public class SandboxGatewayRecord
{
    public long Id { get; set; }

    /// <summary>決済代行会社側の決済 ID。</summary>
    [Required, StringLength(80)]
    public string PaymentId { get; set; } = "";

    /// <summary>冪等キー。同じキーの再要求には同じ結果を返す。</summary>
    [StringLength(64)]
    public string? IdempotencyKey { get; set; }

    /// <summary>加盟店側の注文番号。</summary>
    [StringLength(40)]
    public string? MerchantOrderNo { get; set; }

    /// <summary>台帳上の状態。</summary>
    public PaymentStatus Status { get; set; }

    public decimal Amount { get; set; }
    public decimal CapturedAmount { get; set; }
    public decimal RefundedAmount { get; set; }

    [StringLength(20)]
    public string? CardBrand { get; set; }

    [StringLength(4)]
    public string? CardLast4 { get; set; }

    /// <summary>3-D セキュア認証用のワンタイムトークン。</summary>
    [StringLength(64)]
    public string? ThreeDSecureToken { get; set; }

    /// <summary>コンビニ払いの払込票番号。</summary>
    [StringLength(40)]
    public string? SlipNo { get; set; }

    public DateTime? ExpiresAt { get; set; }

    /// <summary>冪等キーで再要求されたときに返す応答本文。</summary>
    [StringLength(2000)]
    public string? LastResponseJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
