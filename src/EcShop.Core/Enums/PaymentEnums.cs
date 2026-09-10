namespace EcShop.Core.Enums;

/// <summary>支払方法の決済方式。決済代行会社を呼ぶかどうかがこれで決まる。</summary>
public enum PaymentType
{
    /// <summary>オンラインカード決済（与信 → 売上確定）。</summary>
    CardOnline = 1,
    /// <summary>コンビニ払い（払込票を発行し、入金通知を待つ）。</summary>
    ConvenienceStore = 2,
    /// <summary>銀行振込（決済代行会社を介さず、入金を目視で確認する）。</summary>
    BankTransfer = 3,
    /// <summary>代金引換（配送時に回収するため、オンライン決済は行わない）。</summary>
    CashOnDelivery = 4,
}

/// <summary>決済の状態。</summary>
public enum PaymentStatus
{
    /// <summary>オンライン決済が不要（代金引換など）。</summary>
    NotRequired = 0,
    /// <summary>決済開始前。</summary>
    Pending = 10,
    /// <summary>3-D セキュアなど、購入者の追加操作を待っている。</summary>
    RequiresAction = 15,
    /// <summary>入金待ち（コンビニ払い・銀行振込）。</summary>
    AwaitingPayment = 20,
    /// <summary>与信済み（オーソリ取得済み・売上未確定）。</summary>
    Authorized = 30,
    /// <summary>売上確定済み。</summary>
    Captured = 40,
    /// <summary>一部返金済み。</summary>
    PartiallyRefunded = 50,
    /// <summary>全額返金済み。</summary>
    Refunded = 60,
    /// <summary>与信取消済み。</summary>
    Voided = 70,
    /// <summary>決済失敗。</summary>
    Failed = 90,
    /// <summary>期限切れ（与信期限・払込期限を過ぎた）。</summary>
    Expired = 95,
}

/// <summary>決済代行会社とのやり取り 1 回分の種別。</summary>
public enum PaymentTransactionType
{
    /// <summary>与信（オーソリ）。</summary>
    Authorize = 1,
    /// <summary>売上確定（キャプチャ）。</summary>
    Capture = 2,
    /// <summary>与信取消（ボイド）。</summary>
    Void = 3,
    /// <summary>返金。</summary>
    Refund = 4,
    /// <summary>3-D セキュア認証の結果反映。</summary>
    ThreeDSecure = 5,
    /// <summary>決済代行会社からの通知（Webhook）の反映。</summary>
    Webhook = 6,
    /// <summary>払込票の発行（コンビニ払い）。</summary>
    Issue = 7,
}

/// <summary>売上確定のタイミング。</summary>
public enum PaymentCaptureMode
{
    /// <summary>出荷時に売上を確定する（注文時は与信のみ）。</summary>
    OnShipment = 0,
    /// <summary>注文時に即時で売上を確定する。</summary>
    Immediate = 1,
}
