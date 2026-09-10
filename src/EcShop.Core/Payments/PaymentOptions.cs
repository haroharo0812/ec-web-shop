namespace EcShop.Core.Payments;

/// <summary>
/// 決済連携の設定。appsettings.json の "Payments" セクションから読み込む。
/// 実際の決済代行会社へ切り替える場合も、変更するのはこのセクションだけで済むようにしている。
/// </summary>
public sealed class PaymentOptions
{
    /// <summary>設定セクション名。</summary>
    public const string SectionName = "Payments";

    /// <summary>プロセス内の疑似決済会社を使う。</summary>
    public const string TransportInProcess = "inprocess";

    /// <summary>REST API 経由で決済代行会社に接続する。</summary>
    public const string TransportRest = "rest";

    /// <summary>
    /// 接続方式。<c>inprocess</c>（既定）は疑似決済会社を直接呼び、
    /// <c>rest</c> は <see cref="RestBaseUrl"/> の REST API を HTTP で呼び出す。
    /// </summary>
    public string Transport { get; set; } = TransportInProcess;

    /// <summary>REST 接続時の接続先。</summary>
    public string RestBaseUrl { get; set; } = "http://localhost:5280/sandbox-psp";

    /// <summary>REST 接続時の API キー。実運用では利用者シークレットや環境変数から読み込む。</summary>
    public string ApiKey { get; set; } = "sk_sandbox_local_only";

    /// <summary>通知（Webhook）の署名に使う共有シークレット。</summary>
    public string WebhookSecret { get; set; } = "whsec_sandbox_local_only";

    /// <summary>決済代行会社への要求のタイムアウト（秒）。</summary>
    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>コンビニ払いの支払期限（日数）。</summary>
    public int SlipExpiryDays { get; set; } = 7;
}
