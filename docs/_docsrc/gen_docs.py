# ec-web-shop の機能説明書・システム仕様書 JSON を組み立てる
import json, os, re

P = r"C:\Users\HideoA\Desktop\Calude\ec-web-shop"
OUT = os.path.join(P, "docs", "_docsrc")
DESIGN_TXT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ec_design.txt")
I = "img/"

# ---------- スキーマ(db/01_schema.sql) ----------
sql = open(os.path.join(P, "db", "01_schema.sql"), encoding="utf-8-sig").read()
tables = {}
order = []
for m in re.finditer(r"CREATE TABLE \[(\w+)\] \((.*?)\n    \);", sql, re.S):
    name, body = m.group(1), m.group(2)
    cols, cons = [], []
    for line in body.splitlines():
        s = line.strip().rstrip(",")
        if not s: continue
        if s.startswith("CONSTRAINT"):
            cons.append(s.replace("CONSTRAINT ", ""))
            continue
        mm = re.match(r"\[(\w+)\] (\w+(?:\([\w,]+\))?)(.*)$", s)
        col, typ, rest = mm.group(1), mm.group(2), mm.group(3)
        if "IDENTITY" in rest: typ += " IDENTITY"
        cols.append([col, typ, "不可" if "NOT NULL" in rest else "可", ""])
    for c in cons:
        pk = re.match(r"\[PK_\w+\] PRIMARY KEY \((.*?)\)", c)
        if pk:
            for k in re.findall(r"\[(\w+)\]", pk.group(1)):
                for col in cols:
                    if col[0] == k: col[3] = (col[3] + " PK").strip(); col[2] = "不可"
        fk = re.match(r"\[FK_\w+\] FOREIGN KEY \(\[(\w+)\]\) REFERENCES \[(\w+)\] \(\[(\w+)\]\) ON DELETE (\w+(?: \w+)?)", c)
        if fk:
            for col in cols:
                if col[0] == fk.group(1): col[3] = (col[3] + f" FK→{fk.group(2)}({fk.group(4)})").strip()
    tables[name] = {"cols": cols, "cons": cons}
    order.append(name)
for m in re.finditer(r"ALTER TABLE \[(\w+)\] ADD \[(\w+)\] (\w+(?:\([\w,]+\))?)(.*?);", sql):
    t, col, typ, rest = m.groups()
    d = re.search(r"DEFAULT (\S+)", rest)
    tables[t]["cols"].append([col, typ, "不可" if "NOT NULL" in rest else "可", ("既定 " + d.group(1)) if d else ""])
uniq = {}
for m in re.finditer(r"CREATE (UNIQUE )?INDEX \[(\w+)\] ON \[(\w+)\] \((.*?)\)", sql):
    u, ix, t, cs = m.groups()
    uniq.setdefault(t, []).append(("一意索引" if u else "索引", ix, ", ".join(re.findall(r"\[(\w+)\]", cs))))
    if u and len(re.findall(r"\[(\w+)\]", cs)) == 1:
        for col in tables[t]["cols"]:
            if col[0] == re.findall(r"\[(\w+)\]", cs)[0] and "一意" not in col[3]: col[3] = (col[3] + " 一意").strip()
assert len(tables) == 25, len(tables)

# ---------- 列の説明: 設計書(6.3)とエンティティの XML コメント ----------
desc = {}
cur = None
lines = open(DESIGN_TXT, encoding="utf-8").read().splitlines()
st = next(i for i, l in enumerate(lines) if l.startswith("6.3 テーブル定義"))
en = next(i for i, l in enumerate(lines) if l.startswith("6.4 区分値"))
for l in lines[st:en]:
    h = re.match(r"6\.3\.\d+ (\w+)", l.strip())
    if h: cur = h.group(1); continue
    h2 = re.match(r"^\s*(\w+)（[^）]*） \|\s*$", l)
    if h2: cur = h2.group(1); continue
    cells = [c.strip() for c in l.split("|")]
    cells = [c for c in cells if c != ""]
    if len(cells) < 3 or cells[0] in ("列名",) or cur is None: continue
    names = [n.strip() for n in re.split(r"\s*/\s*", cells[0])]
    d = cells[-1]
    parts = re.split(r"／", d)
    for i, n in enumerate(names):
        if not re.fullmatch(r"\w+", n): continue
        desc.setdefault(cur, {})[n] = parts[i] if len(parts) == len(names) and len(names) > 1 else d
ent_dir = os.path.join(P, "src", "EcShop.Core", "Entities")
cls2tab = dict(re.findall(r"DbSet<(\w+)> (\w+)", open(os.path.join(P, "src", "EcShop.Core", "Data", "EcShopDbContext.cs"), encoding="utf-8").read()))
for f in os.listdir(ent_dir):
    s = open(os.path.join(ent_dir, f), encoding="utf-8").read()
    for cm in re.finditer(r"public (?:sealed )?class (\w+)\s*\{(.*?)\n\}", s, re.S):
        t = cls2tab.get(cm.group(1))
        if not t: continue
        for pm in re.finditer(r"/// <summary>(.*?)</summary>\s*(?:\[[^\]]*\]\s*)*public [\w?<>]+ (\w+)", cm.group(2), re.S):
            desc.setdefault(t, {}).setdefault(pm.group(2), " ".join(pm.group(1).split()))
for k, v in {"ShipToPostalCode": "お届け先郵便番号(確定時のスナップショット)", "ShipToPrefecture": "お届け先都道府県", "ShipToCity": "お届け先市区町村",
             "ShipToAddress1": "お届け先番地", "ShipToAddress2": "お届け先建物名"}.items():
    desc.setdefault("Orders", {})[k] = v
for k, v in {"CartId": "かご", "ProductId": "商品", "Quantity": "数量。CHECK 制約で 1 以上", "AddedAt": "投入日時(表示順に使用)"}.items():
    desc.setdefault("CartItems", {})[k] = v
GENERIC = {"Id": "主キー", "CreatedAt": "登録日時", "UpdatedAt": "更新日時", "RowVersion": "同時更新検知用", "IsActive": "有効フラグ", "SortOrder": "表示順",
           "Code": "コード(一意)", "Name": "名称", "Description": "説明", "Fee": "手数料・送料(税込)", "MigrationId": "適用済みマイグレーション ID", "ProductVersion": "EF Core の版"}
for t, v in tables.items():
    for col in v["cols"]:
        col.append(desc.get(t, {}).get(col[0], "") or GENERIC.get(col[0], ""))

TJ = {"__EFMigrationsHistory": "マイグレーション履歴", "AdminUsers": "管理画面の利用者", "AppSettings": "サイト設定", "Categories": "商品カテゴリ", "Coupons": "クーポン",
      "Customers": "会員", "Inquiries": "お問い合わせ", "PaymentMethods": "支払方法", "ShippingMethods": "配送方法", "Products": "商品", "CouponRedemptions": "クーポン利用実績",
      "Carts": "買い物かご", "CustomerAddresses": "お届け先住所帳", "PointTransactions": "ポイント増減履歴", "Orders": "注文", "Favorites": "お気に入り", "Reviews": "レビュー",
      "StockTransactions": "在庫増減履歴", "CartItems": "かご明細", "OrderItems": "注文明細", "OrderStatusHistories": "注文状態遷移履歴", "Payments": "決済",
      "PaymentWebhookEvents": "決済通知(Webhook)", "SandboxGatewayRecords": "疑似決済会社の台帳", "PaymentTransactions": "決済代行会社とのやり取り"}

SYS = "EC Web Shop(Claude Store)"
SUB = "製品販売 Web サイト。購入者向けショップと管理画面を ASP.NET Core 10 MVC + EF Core 10 + SQL Server で実装し、疑似決済会社との決済連携を備える"
COVER = [["版数", "第 1.0 版"], ["発行日", "2026-10-25"], ["対象", "EC Web Shop(EcShop.Web / EcShop.Core、net10.0)"],
         ["動作環境", "Windows ・ .NET 10 SDK ・ SQL Server LocalDB 専用インスタンス (localdb)\\EcShop ・ Chromium 系/Firefox"]]

def img(name, cap, d, width=None):
    b = {"img": I + name, "cap": cap, "desc": d}
    if width: b["width"] = width
    return b

def sec(title, blocks, brk=False):
    return {"title": title, "break": brk, "blocks": blocks}

# ============================== 機能説明書 ==============================
cust = [
    ("C-01", "トップページ", "/", "不要"), ("C-02", "商品一覧・検索", "/products", "不要"), ("C-03", "商品詳細", "/products/details/{id}", "不要"),
    ("C-04", "買い物かご", "/cart", "不要"), ("C-05", "ログイン", "/account/login", "不要"), ("C-06", "会員登録", "/account/register", "不要"),
    ("C-07", "ご利用ガイド", "/home/guide", "不要"), ("C-08", "お問い合わせ", "/home/contact", "不要"), ("C-09", "エラー案内", "/home/status/{code}", "不要"),
    ("C-10", "注文手続き", "/checkout", "必要"), ("C-11", "ご注文内容の確認", "/checkout/confirm(POST)", "必要"), ("C-12", "注文完了", "/checkout/complete/{id}", "必要"),
    ("C-13", "本人認証(3-D セキュア)", "/payments/3ds/{token}", "必要"), ("C-14", "マイページトップ", "/account", "必要"), ("C-15", "注文履歴", "/account/orders", "必要"),
    ("C-16", "注文詳細", "/account/orderdetail/{id}", "必要"), ("C-17", "お気に入り", "/account/favorites", "必要"), ("C-18", "ポイント履歴", "/account/points", "必要"),
    ("C-19", "お届け先の管理", "/account/addresses", "必要"), ("C-20", "お届け先の追加・編集", "/account/addressedit[/{id}]", "必要"),
    ("C-21", "会員情報の変更", "/account/profile", "必要"), ("C-22", "パスワードの変更", "/account/password", "必要")]
adm = [
    ("A-00", "管理ログイン", "/admin/auth/login", "―"), ("A-01", "ダッシュボード", "/admin", "Staff 以上"), ("A-02", "受注一覧", "/admin/orders", "Staff 以上"),
    ("A-03", "受注詳細(決済パネル含む)", "/admin/orders/details/{id}", "Staff 以上"), ("A-04", "決済一覧", "/admin/payments", "Staff 以上"),
    ("A-05", "決済通知ログ", "/admin/payments/webhooks", "Staff 以上"), ("A-06", "商品一覧", "/admin/products", "Staff 以上"),
    ("A-07", "商品の登録・編集", "/admin/products/edit[/{id}]", "Staff 以上"), ("A-08", "カテゴリ管理", "/admin/categories", "Staff 以上"),
    ("A-09", "カテゴリの登録・編集", "/admin/categories/edit[/{id}]", "Staff 以上"), ("A-10", "レビュー管理", "/admin/reviews", "Staff 以上"),
    ("A-11", "会員一覧", "/admin/customers", "Staff 以上"), ("A-12", "会員詳細", "/admin/customers/details/{id}", "Staff 以上(ポイント調整は Administrator)"),
    ("A-13", "クーポン管理", "/admin/coupons", "Staff 以上"), ("A-14", "クーポンの登録・編集", "/admin/coupons/edit[/{id}]", "Staff 以上"),
    ("A-15", "お問い合わせ管理", "/admin/inquiries", "Staff 以上"), ("A-16", "売上レポート", "/admin/reports", "Staff 以上"), ("A-17", "サイト設定", "/admin/settings", "Administrator")]

fs = {"system": SYS, "doc": "機能説明書", "subtitle": SUB, "out": "../機能説明書.pdf", "cover": COVER, "chapters": []}
C = fs["chapters"]
C.append({"title": "はじめに", "sections": [
    sec("本書の目的", [{"p": "本書は製品販売 Web サイト「EC Web Shop」(画面上のショップ名は Claude Store)の購入者向け画面と管理画面の全画面について、画面イメージとともに機能と操作を説明する。"},
        {"p": "画面イメージは、アプリを空いているポート(http://localhost:5391)で起動し、撮影専用のデータベース EcShopDb_DocShot(初期データを自動投入、撮影後に削除)に対して Edge(headless)で取得した。注文の確定・設定の保存・メール等の状態を変える操作は行っていない(かごへの投入は撮影用 DB 上で行った)。画面のデータはすべて初期データの架空のものである。"},
        {"note": "ログイン画面・管理ログイン画面には動作確認用アカウントのパスワードが表示されるが、本書の画像ではパスワード欄を伏せ字にしている。"}], False),
    sec("システムの概要", [{"p": "Web ブラウザから利用する製品販売サイトで、商品の閲覧から注文確定までを行う購入者向けショップと、受注処理・商品管理・売上集計を行う管理画面の 2 つで構成する。1 つの ASP.NET Core アプリケーションとして動作し、同じデータベースを参照する。外部通信は行わず、商品画像はアプリ内で SVG を生成し、決済も同梱の疑似決済会社 SandboxPay で完結する。"},
        {"items": [("商品カタログ", "カテゴリ(大分類 5・小分類 14)、キーワード検索、価格帯・在庫での絞り込み、5 種類の並び替え、12 件ごとのページング。"),
                   ("買い物かご", "未ログインでも Cookie で保持し、ログイン時に会員のかごへ統合する。クーポンの試算ができる。"),
                   ("注文手続き", "住所帳からの選択/手入力、配送方法 3 種、支払方法 4 種、希望お届け日、クーポン、ポイント、備考。条件を変えるとその場で金額を再計算する。"),
                   ("決済", "カード(与信・3-D セキュア)、コンビニ払い(払込票・入金通知)、銀行振込、代金引換。"),
                   ("マイページ", "注文履歴・詳細・出荷前キャンセル、お気に入り、ポイント履歴、お届け先、会員情報、パスワード。"),
                   ("レビュー・お問い合わせ", "購入済み商品へのレビュー投稿(承認後公開)、お問い合わせフォーム。"),
                   ("管理画面", "ダッシュボード、受注・決済、商品・在庫・カテゴリ、レビュー、会員・ポイント、クーポン、お問い合わせ、売上レポート、サイト設定。")], "head": "主な機能"}]),
    sec("動作環境", [{"table": {"head": ["項目", "内容"], "widths": ["36mm", ""], "rows": [
        ["サーバー", "Windows 上の単一プロセス(dotnet run)。.NET 10 SDK"], ["データベース", "SQL Server LocalDB の専用インスタンス (localdb)\\EcShop、DB 名 EcShopDb"],
        ["ブラウザー", "Chromium 系・Firefox の最新版(設計書の想定)。幅 720px 以下ではヘッダー・グリッドを 1 列に折り返す"], ["URL", "ショップ http://localhost:5280/ 、管理画面 http://localhost:5280/admin(start.cmd の既定)"]]}}]),
    sec("起動と終了", [{"ul": ["初回は setup-database.cmd で専用インスタンス EcShop を作成し、db\\01_schema.sql でスキーマを作る(省略しても start.cmd の初回起動で自動作成)。",
        "start.cmd でインスタンスの確認・起動 → ブラウザーを開く → dotnet run(起動プロファイル「EcShop (HTTP only)」、ポート 5280)。初回はマイグレーション適用と初期データ投入(商品 47・会員 3・受注 45 など)を行う。",
        "終了はコンソールで Ctrl + C。", "reset-database.cmd は EcShopDb を削除し、次回起動で初期状態に戻す(Y/N の確認あり)。", "run-tests.cmd は自動テスト(128 件)を EcShopDb_Test で実行する。"]}]),
    sec("利用者と権限", [{"table": {"head": ["区分", "認証", "できること"], "widths": ["30mm", "36mm", ""], "rows": [
        ["未ログイン利用者", "―", "商品の閲覧・検索、かごへの投入、お問い合わせ"], ["会員", "Cookie(ecshop.customer、14 日)", "上記に加え、注文、注文履歴・キャンセル、お気に入り、ポイント、お届け先、レビュー投稿"],
        ["運用担当(Staff)", "Cookie(ecshop.admin、8 時間)", "管理画面のサイト設定・ポイント調整以外"], ["管理者(Administrator)", "同上", "管理画面のすべて"]]}},
        {"p": "初期データとして会員 3 名(taro@example.com ほか)と管理画面の利用者 2 名(admin=管理者、staff=運用担当)が登録される。パスワードは本書には記載しない(README とログイン画面に記載がある)。会員用と管理用の Cookie は別なので、1 つのブラウザーで両方に同時にログインできる。"}]),
    sec("用語", [{"items": [("かご", "買い物かご。未ログインでも Cookie(ecshop.cart)の GUID で保持する。"), ("引き当て", "注文確定時に在庫数を減らして確保する処理。"),
        ("与信", "カード会社の利用枠を確保すること(請求はまだ立たない)。"), ("売上確定", "与信済みの決済の請求を確定すること(既定では出荷時)。"),
        ("3-D セキュア", "カード会社による本人認証。"), ("払込票", "コンビニ払いの払込票番号・支払先・期限。"), ("Webhook", "決済代行会社から本システムへの通知(入金など)。"),
        ("軽減税率", "飲食料品に適用する 8%。標準は 10%。")], "head": "用語"}]),
]})
C.append({"title": "画面構成", "sections": [
    sec("画面一覧(購入者向け)", [{"table": {"head": ["画面 ID", "画面名", "URL", "ログイン"], "widths": ["16mm", "50mm", "", "18mm"], "rows": [list(x) for x in cust]}}], False),
    sec("画面一覧(管理画面)", [{"table": {"head": ["画面 ID", "画面名", "URL", "権限"], "widths": ["16mm", "50mm", "", "40mm"], "rows": [list(x) for x in adm]}}], False),
    sec("画面遷移", [{"diagram": """<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 780 300' width='100%' font-family='Meiryo UI, sans-serif' font-size='11'>
<defs><marker id='a' markerWidth='8' markerHeight='8' refX='7' refY='4' orient='auto'><path d='M0,0 L8,4 L0,8 z' fill='#52606d'/></marker></defs>
<g fill='#eef3fb' stroke='#1e5aa8'>
<rect x='10' y='20' width='90' height='40' rx='5'/><rect x='130' y='20' width='100' height='40' rx='5'/><rect x='260' y='20' width='100' height='40' rx='5'/>
<rect x='390' y='20' width='100' height='40' rx='5'/><rect x='520' y='20' width='100' height='40' rx='5'/><rect x='650' y='20' width='110' height='40' rx='5'/>
<rect x='390' y='110' width='100' height='40' rx='5'/><rect x='520' y='110' width='100' height='40' rx='5'/><rect x='650' y='110' width='110' height='40' rx='5'/>
<rect x='130' y='110' width='100' height='40' rx='5'/><rect x='260' y='110' width='100' height='40' rx='5'/></g>
<g text-anchor='middle'><text x='55' y='44'>トップ</text><text x='180' y='44'>商品一覧</text><text x='310' y='44'>商品詳細</text><text x='440' y='44'>買い物かご</text>
<text x='570' y='44'>注文手続き</text><text x='705' y='44'>内容の確認</text><text x='440' y='134'>ログイン</text><text x='570' y='134'>3-D セキュア</text><text x='705' y='134'>注文完了</text>
<text x='180' y='134'>マイページ</text><text x='310' y='134'>注文履歴・詳細</text></g>
<g stroke='#52606d' fill='none' marker-end='url(#a)'><line x1='100' y1='40' x2='128' y2='40'/><line x1='230' y1='40' x2='258' y2='40'/><line x1='360' y1='40' x2='388' y2='40'/>
<line x1='490' y1='40' x2='518' y2='40'/><line x1='620' y1='40' x2='648' y2='40'/><line x1='705' y1='60' x2='705' y2='108'/><line x1='690' y1='60' x2='600' y2='108'/>
<line x1='620' y1='130' x2='648' y2='130'/><line x1='540' y1='60' x2='470' y2='108'/><line x1='230' y1='130' x2='258' y2='130'/></g>
<text x='470' y='92' font-size='10'>未ログイン</text><text x='712' y='90' font-size='10'>確定</text><text x='585' y='92' font-size='10'>要認証</text>
<rect x='10' y='190' width='760' height='96' rx='6' fill='#f7faf9' stroke='#1b7a5a'/><text x='22' y='210' font-weight='bold'>管理画面(/admin)</text>
<text x='22' y='232'>管理ログイン → ダッシュボード。左メニュー: 受注管理(ダッシュボード / 受注一覧 / 決済一覧 / 決済通知ログ)、商品管理(商品一覧 / カテゴリ / レビュー)、</text>
<text x='22' y='252'>顧客・販促(会員一覧 / クーポン / お問い合わせ)、分析・設定(売上レポート / サイト設定 ※管理者のみ表示)。一覧 → 詳細・編集 → 保存で一覧へ戻る。</text>
<text x='22' y='272'>上部バー: ログイン者名と権限、「ショップを表示」(別タブ)、ログアウト。</text>
</svg>""", "cap": "主な画面遷移", "desc": "購入者はトップ・一覧・詳細からかごに入れ、注文手続き → 内容の確認 → 注文完了へ進む。未ログインで注文手続きに進むとログイン画面へ誘導される。カードで本人認証が必要な場合は 3-D セキュアの画面を経由する。管理画面は左メニューから各画面を開く。"}]),
    sec("共通レイアウト(購入者向け)", [img("c01_トップ_1.png", "購入者向けの共通レイアウト(トップページ上部)", "上部の固定ヘッダーにロゴ、検索欄、マイページ/ログイン・会員登録・お気に入り・ログアウト・カート(件数バッジ)を表示する。その下にカテゴリのナビゲーション(トップ/すべての商品/大分類 5 つ/ご利用ガイド/お問い合わせ)がある。"),
        {"items": [("検索欄", "商品名・メーカー・商品コード・概要を対象にキーワードで検索し、商品一覧を表示する。"), ("ログイン / 会員登録", "未ログイン時に表示。ログイン後は「マイページ(氏名)」「お気に入り」「ログアウト」に変わる。"),
                   ("カート", "買い物かごを開く。かご内の点数をバッジで表示する。"), ("カテゴリナビ", "大分類ごとの商品一覧へ移動する。"),
                   ("メッセージ", "処理結果(成功・エラー・お知らせ)を画面上部に色分けして表示する。"), ("フッター", "ショップの説明、ショッピング・ご案内のリンク、管理画面へのリンク。")], "head": "要素"},
        {"p": "価格は税込を主に表示し、税抜と消費税額を併記する。商品画像は商品名・カテゴリ・商品コードから自動生成した SVG を表示する(ImageUrl が設定されていればそれを使う)。"}]),
    sec("共通レイアウト(管理画面)", [img("a20_ダッシュボード_運用担当.png", "管理画面の共通レイアウト(運用担当でログイン)", "左のサイドメニューに 4 グループ(受注管理・商品管理・顧客・販促・分析・設定)の画面を並べ、上部バーにログイン者名と権限、「ショップを表示」、ログアウトを表示する。運用担当(Staff)では「サイト設定」がメニューに出ない。"),
        {"p": "一覧画面は条件(キーワード・状態・期間等)を入れて「検索」、「条件クリア」で初期化する。20 件ごとのページャーを持つ一覧がある。管理画面の価格は税抜を主に表示する。"}]),
]})
C.append({"title": "購入者向け画面(閲覧・かご)", "sections": [
    sec("トップページ", [img("c01_トップ_1.png", "トップページ(上部)", "メインビジュアル(送料無料条件・ポイント還元・支払方法の案内と「商品を見る」)、利用できるクーポン、おすすめ商品、カテゴリから探す を表示する。"),
        img("c01_トップ_2.png", "トップページ(下部)", "売れ筋ランキング(直近の注文実績から集計、キャンセル分を除く)と新着商品を表示する。在庫切れの商品は「在庫切れ」と表示し、かごに入れられない。"),
        {"items": [("ご利用いただけるクーポン", "有効期間内のクーポンのコード・内容・期限を表示する。"), ("おすすめ商品", "管理画面で「おすすめ」にした公開商品。"),
                   ("商品カード", "画像、カテゴリ、商品名、評価(公開レビューの平均と件数)、参考価格(打ち消し)と税込価格、SALE/NEW/軽減税率のラベル、「カートに入れる」(数量 1 で投入)。"),
                   ("カテゴリから探す", "大分類ごとに小分類へのリンクを並べる。"), ("売れ筋ランキング・新着商品", "「すべて見る」で商品一覧へ。")], "head": "要素"}], False),
    sec("商品一覧・検索", [img("c02_商品一覧_1.png", "商品一覧(すべての商品)", "左にカテゴリのツリーと絞り込み(価格帯・在庫ありのみ)、右に件数・並び替えと商品カードを 3 列で表示する。"),
        img("c02_商品一覧_2.png", "商品一覧(下部とページャー)", "1 ページ 12 件で、下部のページャーでページを移動する。"),
        img("c03_商品検索結果.png", "キーワード検索の結果", "「コーヒー」で検索し、価格が安い順に並べた例。見出しが「「キーワード」の検索結果」になる。"),
        {"items": [("カテゴリ", "大分類を選ぶと配下の小分類を含めて表示する。"), ("価格(税込)", "下限・上限の金額で絞り込む。"), ("在庫ありのみ表示", "在庫 0 の商品を除く。"),
                   ("絞り込む", "条件を適用する。"), ("並び替え", "おすすめ順 / 新着順 / 価格が安い順 / 価格が高い順 / 評価が高い順。"), ("ページャー", "12 件ごと。")], "head": "要素"}]),
    sec("商品詳細", [img("c04_商品詳細_1.png", "商品詳細(上部)", "左に商品画像と商品説明、右に価格(税込・本体価格・消費税・獲得予定ポイント)、送料無料の案内、在庫状況、数量、「カートに入れる」「お気に入りに追加」、商品コード・メーカー・カテゴリ・税率・在庫の表を表示する。"),
        img("c04_商品詳細_2.png", "商品詳細(下部)", "カスタマーレビュー(公開済みのみ、平均評価と件数)と同じカテゴリの商品を表示する。購入済みの会員にはレビュー投稿欄が表示される。"),
        {"items": [("数量", "1 〜 1 注文あたりの上限数(在庫数を超えない範囲)から選ぶ。"), ("カートに入れる", "かごへ投入する。在庫・上限を超える場合は理由を表示し、かごは変更しない。在庫 0 なら「在庫切れ」で押せない。"),
                   ("お気に入りに追加(要ログイン)", "お気に入りに登録・解除する。未ログインならログインへ。"), ("レビュー投稿", "評価(1〜5)・タイトル(80 文字)・本文(1000 文字)。その商品を含む注文(キャンセル以外)を持つ会員だけ、1 商品 1 件まで。既定では管理側の承認後に公開。")], "head": "要素"}]),
    sec("買い物かご", [img("c05_かご_空.png", "買い物かご(空)", "かごが空のときの表示。"),
        img("m13_かご.png", "買い物かご(商品 2 点・クーポン試算)", "かごの明細(画像・商品名・単価・数量・小計・削除)と、右側にお支払い金額の試算(商品計・クーポン割引・消費税・送料・合計・獲得ポイント)、クーポンコード入力、「レジに進む」を表示する。"),
        {"items": [("数量", "変更するとかごを更新する(上限・在庫を超えると理由を表示)。"), ("削除 / すべて削除", "明細を削除する / かごを空にする。"),
                   ("クーポンコード・適用", "試算にだけ反映する(消し込みは注文確定時)。注文手続き画面にも引き継ぐ。"), ("レジに進む", "注文手続きへ。未ログインならログイン画面へ。"),
                   ("買い物を続ける", "商品一覧へ戻る。"), ("送料の注記", "送料は通常配送で試算し、配送方法は注文手続きで変更できる。")], "head": "要素"}]),
    sec("ご利用ガイド・お問い合わせ・エラー", [img("c08_ご利用ガイド.png", "ご利用ガイド", "ご注文の流れ、配送・送料(配送方法ごとの送料・無料条件・お届け目安)、お支払い方法と手数料、ポイント、価格と消費税、キャンセル・返品を説明する。"),
        img("c09_お問い合わせ.png", "お問い合わせ", "お名前・メールアドレス・件名・お問い合わせ内容を入力して「送信する」。送信内容は管理画面に未対応として蓄積される(メールは送らない)。"),
        {"items": [("お名前 *", "60 文字以内。"), ("メールアドレス *", "形式を検査、120 文字以内。"), ("件名 *", "120 文字以内。"), ("お問い合わせ内容 *", "2000 文字以内。"), ("送信する", "登録して完了メッセージを表示する。")], "head": "入力項目"},
        img("c10_エラー404.png", "エラー案内(404)", "存在しない URL や他人の注文などを開いたときの案内画面(/home/status/{code})。トップへ戻るリンクがある。")]),
]})
C.append({"title": "購入者向け画面(会員・注文)", "sections": [
    sec("ログイン", [img("c06_ログイン.png", "ログイン", "メールアドレスとパスワードでログインする。下に動作確認用アカウントの一覧(本書ではパスワードを伏せ字)を表示する。未ログインで注文手続きなど会員専用の画面を開いた場合もこの画面へ誘導され、ログイン後に元の画面へ戻る。"),
        {"items": [("メールアドレス *", "形式を検査する。"), ("パスワード *", "照合に失敗するとエラーを表示する。"), ("ログイン", "成功すると未ログイン時のかごを会員のかごへ統合する(同一商品は数量合算、上限・在庫で切り詰め)。"),
                   ("会員登録(無料)", "会員登録画面へ。")], "head": "要素"}], False),
    sec("会員登録", [img("c07_会員登録.png", "会員登録", "ログイン情報(メールアドレス・パスワード・確認)とお客様情報(氏名・フリガナ・電話・住所)を入力し、利用規約に同意して「この内容で登録する」。登録ボーナスポイント(初期値 500)を付与し、住所を住所帳に自動登録する。"),
        {"items": [("メールアドレス *", "形式・120 文字以内。登録済みならエラー。小文字で保存。"), ("パスワード * / 確認 *", "8 文字以上。確認と一致しないとエラー。"), ("氏名 *", "60 文字以内。"),
                   ("フリガナ・電話番号・郵便番号・都道府県・市区町村・番地・建物名", "任意(桁数制限あり)。"), ("利用規約に同意 *", "同意しないとエラー。")], "head": "入力項目"}]),
    sec("注文手続き", [img("m14_注文手続き_1.png", "注文手続き(お届け先・配送方法)", "3 ステップ(お届け先・お支払い → ご注文内容の確認 → 完了)の 1 番目。登録済みのお届け先から選ぶか手入力し、配送方法を選ぶ。右側にご注文内容と金額を表示する。"),
        img("m14_注文手続き_2.png", "注文手続き(希望お届け日・支払方法・クーポン・ポイント・備考)", "希望お届け日、お支払い方法(クレジットカード/銀行振込/代金引換 330 円/コンビニ払い 220 円)、クーポンコード、利用ポイント(保有数を表示)、備考を入力する。"),
        {"items": [("登録済みのお届け先から選ぶ", "選ぶと下の入力欄と金額に反映する。"), ("お届け先氏名 * / 電話番号 / 郵便番号 * / 都道府県 * / 市区町村 * / 番地 * / 建物名", "必須項目は未入力だとエラー。"),
                   ("配送方法 *", "通常配送 660 円(税込 10,000 円以上で無料)、お急ぎ便 1,100 円、クール便 1,320 円。"), ("希望お届け日", "指定しない場合は最短。"),
                   ("お支払い方法 *", "手数料を金額に加算する。"), ("クーポンコード", "有効期間・利用回数・最低注文金額・1 人あたり回数を検査する。"), ("利用ポイント", "0 以上。保有残高と請求額を超えないよう自動で切り詰める。"),
                   ("備考", "500 文字以内。"), ("入力内容で金額を再計算する", "配送・支払・お届け先を変えると JavaScript が自動で押す。JavaScript 無効時は手で押す。"),
                   ("確認画面へ進む", "入力を検査して確認画面へ。"), ("カートに戻る", "かごへ戻る。")], "head": "入力項目・ボタン"}]),
    sec("ご注文内容の確認", [img("m15_注文内容の確認.png", "ご注文内容の確認(クレジットカード選択時)", "お届け先、配送・お支払い、ご注文商品、お支払い金額を確認する。カード払いのときはカード情報の入力欄と「動作確認用のテストカード番号」の案内を表示する。「この内容で注文する」で確定、「入力内容を修正する」で入力画面へ戻る。"),
        {"items": [("カード番号 *", "決済代行会社へ送るだけで本システムには保存しない(ブランドと下 4 桁のみ保存)。入力エラーで画面を出し直すときも書き戻さない。"),
                   ("有効期限 *(月・年) / セキュリティコード * / カード名義", "Luhn の検査数字、ブランド、有効期限、セキュリティコードの桁数を検査する。"),
                   ("この内容で注文する", "在庫引き当て・注文番号採番・ポイント増減・クーポン消し込みを 1 トランザクションで行い、コミット後に決済(与信・払込票発行)を行う。決済が通らなければ注文を取り消し、在庫・ポイント・クーポン・かごを元に戻す。"),
                   ("入力内容を修正する", "注文手続きへ戻る。")], "head": "要素"},
        {"note": "本書の作成では「この内容で注文する」は押していない(状態を変える操作のため)。"}]),
    sec("注文完了", [img("m11_注文完了_コンビニ.png", "注文完了(コンビニ払い)", "注文番号と「ご注文ありがとうございました」、ご注文商品、お届け先・お支払い、お支払い金額、お支払い状況(払込票番号・支払先・支払期限)を表示する。初期データの注文を表示した。"),
        img("m12_注文完了_カード.png", "注文完了(クレジットカード)", "お支払い状況にカードのブランドと下 4 桁、決済状態(与信済など)を表示する。"),
        {"p": "銀行振込の場合は振込先を表示する。表示できるのは自分の注文だけで、他の会員の注文は 404 になる。"}]),
    sec("本人認証(3-D セキュア)", [{"p": "カード番号が本人認証を要するテストカード(4000 0000 0000 3220)のとき、注文確定後にこの画面(/payments/3ds/{token})へ遷移する。ご注文番号・ご請求金額・カードを表示し、「認証を完了する」で与信済、「認証に失敗させる(検証用)」で決済失敗(注文取消・かご復元)となる。トークンは一度で消去され、他の会員のトークンでは表示できない。"},
        {"note": "この画面は注文の確定(状態を変える操作)を行わないと表示できないため、撮影していない。初期データにも認証待ちの決済(ActionToken)は無かった。"}]),
    sec("マイページ", [img("m01_マイページ.png", "マイページトップ", "左にマイページのメニュー(マイページトップ/注文履歴/お気に入り/ポイント履歴/お届け先の管理/会員情報の変更/パスワードの変更)、右に保有ポイント等の概要、最近のご注文、ご登録情報を表示する。"),
        img("m02_注文履歴_1.png", "注文履歴", "注文ごとに注文番号・注文日・状態・お届け先・配送方法・お支払い・合計金額と商品を表示する。"),
        img("m02_注文履歴_2.png", "注文履歴(下部とページャー)", "ページャーで過去の注文をたどる。")]),
    sec("注文詳細", [img("m03_注文詳細_カード.png", "注文詳細(カード払い・受付)", "ご注文商品(単価・税率・数量・小計)、お届け先・お支払い、ご注文の履歴(状態遷移)、お支払い金額、お支払い状況を表示する。出荷前なら「注文をキャンセル」を表示する。"),
        img("m04_注文詳細_コンビニ.png", "注文詳細(コンビニ払い・入金待ち)", "お支払い状況に払込票番号・支払先・支払期限を表示する。"),
        {"items": [("注文をキャンセル", "受付・入金確認済・出荷準備中のときだけ。理由を入れてキャンセルすると在庫・ポイント・クーポンを戻し、与信済なら取消、売上確定済なら返金する。取消・返金に失敗した場合はキャンセルしない。"),
                   ("お問い合わせ番号", "出荷時に管理画面で入力された追跡番号。")], "head": "要素"}]),
    sec("お気に入り・ポイント履歴", [img("m05_お気に入り.png", "お気に入り", "登録した商品をカードで表示し、「お気に入りから削除」で解除する。"),
        img("m06_ポイント履歴.png", "ポイント履歴", "保有ポイントと、増減の記録(日時・種別(購入付与/利用/返還/調整)・内容・増減・残高)を表示する。")]),
    sec("お届け先の管理", [img("m07_お届け先一覧.png", "お届け先の管理", "登録済みのお届け先を一覧表示する(既定のお届け先に「既定」ラベル)。追加・編集・削除ができる。"),
        img("m08_お届け先編集.png", "お届け先の追加・編集", "表示名・氏名・電話・住所を入力し「保存する」。「既定のお届け先にする」をオンで保存すると、ほかの既定を自動で外す。"),
        {"items": [("表示名 *", "自宅・勤務先など(30 文字)。"), ("お届け先氏名 *", "60 文字。"), ("電話番号", "任意。"), ("郵便番号 * / 都道府県 * / 市区町村 * / 番地 *", "必須。"),
                   ("建物名・部屋番号", "任意。"), ("既定のお届け先にする", "注文手続きで最初に選ばれる。"), ("削除", "一覧から削除する(自分のお届け先のみ)。")], "head": "入力項目"}]),
    sec("会員情報・パスワードの変更", [img("m09_会員情報変更.png", "会員情報の変更", "氏名・フリガナ・電話・住所を変更する。メールアドレスは表示のみで変更できない。"),
        img("m10_パスワード変更.png", "パスワードの変更", "現在のパスワード・新しいパスワード・確認を入力して「変更する」。現在のパスワードが違う場合や確認と一致しない場合はエラー。新しいパスワードは 8 文字以上。")]),
]})
C.append({"title": "管理画面(受注・決済)", "sections": [
    sec("管理ログイン", [img("a00_管理ログイン.png", "管理画面ログイン", "ログイン ID とパスワードでログインする。下に動作確認用アカウント(本書ではパスワードを伏せ字)を表示する。"),
        {"items": [("ログイン ID * / パスワード *", "AdminUsers で照合する。無効なアカウントはログインできない。"), ("ログイン", "成功するとダッシュボード(または元の画面)へ。"), ("ショップへ戻る", "ショップのトップへ。")], "head": "要素"},
        img("a21_運用担当でサイト設定.png", "権限の無い画面を開いたとき", "運用担当(Staff)でサイト設定の URL を直接開くと、アクセス拒否としてこのログイン画面に戻される。")], False),
    sec("ダッシュボード", [img("a01_ダッシュボード.png", "ダッシュボード(管理者)", "本日の売上と件数、今月の売上と件数、未処理の受注(出荷準備中の件数)、会員数と公開商品数、要対応(レビュー承認待ち・未対応の問い合わせ)のタイル、直近 14 日の売上推移のグラフ、直近の受注 8 件、在庫が少ない商品 8 件を表示する。"),
        {"items": [("受注一覧を開く", "受注一覧へ。"), ("直近 14 日の売上推移", "キャンセル・返金を除く受注ベース。"), ("直近の受注", "注文番号・会員・金額・状態。「すべて見る」で受注一覧へ。"),
                   ("在庫が少ない商品", "在庫が安全在庫以下の商品(商品・カテゴリ・在庫・安全在庫)。「商品一覧」へのリンク。")], "head": "要素"}]),
    sec("受注一覧", [img("a02_受注一覧.png", "受注一覧", "キーワード(注文番号・氏名・メール)、ステータス、注文日の期間で検索し、20 件ごとに表示する。"),
        {"items": [("CSV で書き出す", "期間指定の受注を明細 1 行ごとに CSV(UTF-8 BOM 付き)で出力する。"), ("キーワード / ステータス / 注文日(開始・終了)", "検索条件。"), ("検索 / 条件クリア", "検索する / 条件を初期化する。"),
                   ("一覧の列", "注文番号、注文日時、会員、お届け先、配送 / 支払、請求金額、決済(状態)、状態、詳細。")], "head": "要素"}]),
    sec("受注詳細", [img("a03_受注詳細_カード与信済.png", "受注詳細(カード・与信済)", "注文明細、お届け先、会員・お支払い、管理メモ、ステータス履歴、金額、決済パネル(決済方式・決済 ID・カード・請求額・与信日時・期限、売上確定/与信取消ボタン)、決済代行会社とのやり取り、ステータスの変更を表示する。"),
        img("a04_受注詳細_コンビニ入金待ち.png", "受注詳細(コンビニ払い・入金待ち)", "決済パネルに払込票番号と「入金通知を送信(検証用)」を表示する。"),
        {"items": [("管理メモ・メモを保存", "管理用のメモを保存する。"), ("ステータスの変更", "遷移規則で許される次のステータスだけを選択肢に出す。出荷時は追跡番号を記録する。備考は履歴に残る。キャンセル・返金を選ぶと在庫・ポイント・クーポンを自動で戻す。"),
                   ("売上を確定する", "与信済のカード決済を売上確定する。"), ("与信を取り消す", "与信済の決済を取り消す。"), ("返金する", "売上確定済の決済を、金額(最大は返金可能額)と理由を指定して返金する(一部返金可)。"),
                   ("入金通知を送信(検証用)", "コンビニ払いの入金を疑似的に発生させ、署名付きの Webhook を本システムの受信口へ送る。"), ("決済代行会社とのやり取り", "日時・種別・金額・結果・通信内容(秘匿情報はマスク済み)・操作者。")], "head": "要素"},
        {"note": "状態遷移: 受付 → 入金確認済/出荷準備中/キャンセル、入金確認済 → 出荷準備中/キャンセル/返金済、出荷準備中 → 出荷済/キャンセル/返金済、出荷済 → 完了/返金済、完了 → 返金済。出荷済への変更で与信済のカードを売上確定(既定設定)、完了への変更で代金引換を回収済みとする。"}]),
    sec("決済一覧・決済通知ログ", [img("a05_決済一覧.png", "決済一覧", "接続中の決済代行会社(連携先・接続方式・売上確定のタイミング)と、決済の一覧(注文番号・決済方式・決済 ID・カード/払込票・請求額・確定額・返金額・状態・受注詳細)を表示する。キーワード(注文番号・決済 ID・払込票番号)、決済状態、決済方式で絞り込める。"),
        img("a06_決済通知ログ.png", "決済通知(Webhook)ログ", "受信設定(受信 URL・署名ヘッダー・署名の方式・二重受信の扱い)と、受信した通知の一覧(受信日時・決済代行会社・通知 ID/種別・署名の検証結果・処理・結果・本文)を表示する。初期データでは通知が無いため一覧は空。")]),
]})
C.append({"title": "管理画面(商品・顧客・分析)", "sections": [
    sec("商品一覧", [img("a07_商品一覧.png", "商品一覧(管理)", "キーワード・カテゴリ・公開状態で絞り込み、非公開の商品も含めて表示する。"),
        {"items": [("商品を新規登録", "商品の登録画面へ。"), ("一覧の列", "商品コード/商品名、税抜単価、税率、在庫、公開、操作。"), ("公開 / 非公開の切替", "一覧からワンクリックで切り替える。"), ("編集", "商品の編集画面へ。")], "head": "要素"}], False),
    sec("商品の登録・編集", [img("a08_商品編集.png", "商品の編集", "商品情報、価格・数量、表示設定を入力して「保存する」。右側で在庫の入出庫を登録し、在庫履歴(最新 20 件)を確認する。"),
        img("a09_商品登録.png", "商品の新規登録", "新規登録では初期在庫を入力できる(入力した場合のみ入庫として記録)。在庫の入出庫欄は表示されない。"),
        {"items": [("商品コード(SKU)*", "一意。"), ("カテゴリ *", "大分類 > 小分類から選ぶ。"), ("商品名 *", "120 文字。"), ("メーカー / 概要 / 商品説明", "概要とメーカーは一覧・検索の対象。"),
                   ("税抜単価(円)* / 参考価格(税抜・任意)", "参考価格は税抜単価より高い場合のみ打ち消し表示。"), ("消費税率 *", "標準税率 10% / 軽減税率 8%。"), ("1 回の注文での上限数 *", "かご投入時の上限。"),
                   ("安全在庫", "この数以下で在庫僅少の警告。"), ("現在の在庫数", "既存商品は読み取り専用。在庫は入出庫で更新する。"), ("画像 URL", "未指定なら自動生成した画像。"),
                   ("ショップに公開する / おすすめ商品に表示する", "公開状態とトップのおすすめ枠。"), ("店頭表示を確認", "ショップの商品詳細を別タブで開く。"),
                   ("在庫の入出庫", "種別(入庫/棚卸調整/返品戻し)・増減数(減らす場合はマイナス)・メモで「在庫を更新」。在庫がマイナスになる操作は拒否する。")], "head": "入力項目"}]),
    sec("カテゴリ管理", [img("a10_カテゴリ一覧.png", "カテゴリ管理", "コード・カテゴリ名・親カテゴリ・表示順・状態の一覧。「カテゴリを追加」、各行の「編集」「削除」。商品または子カテゴリが残っているカテゴリは削除できない。"),
        img("a11_カテゴリ編集.png", "カテゴリの編集", "カテゴリコード *、カテゴリ名 *、親カテゴリ(空なら大分類)、表示順、ショップに表示する を入力して「保存する」。")]),
    sec("レビュー管理", [img("a12_レビュー管理.png", "レビュー管理", "公開状態(承認待ち/公開中/非公開)で絞り込み、投稿日・商品・投稿者・評価・内容・状態を表示する。各行の「公開する」「非公開」で状態を変える。")]),
    sec("会員管理", [img("a13_会員一覧.png", "会員一覧", "キーワードで検索し、氏名・メールアドレス・電話番号・ご住所・ポイント・状態・登録日を表示する。「詳細」で会員詳細へ。"),
        img("a14_会員詳細.png", "会員詳細", "会員情報(保有ポイント・登録日・最終ログイン)、注文履歴(最新 20 件)、アカウント操作(有効/無効の切替)、ポイントの調整を表示する。"),
        {"items": [("アカウントの有効 / 無効", "無効にするとログインできず、発行済みの Cookie も次のリクエストで無効になる。"), ("ポイントの調整(管理者のみ)", "増減ポイント(減らす場合はマイナス)と理由を入れて「ポイントを調整」。履歴に理由を残す。")], "head": "操作"}]),
    sec("クーポン管理", [img("a15_クーポン一覧.png", "クーポン管理", "コード・名称・割引・最低注文額・有効期間・利用実績・状態の一覧。「クーポンを追加」「編集」。"),
        img("a16_クーポン編集.png", "クーポンの編集", "クーポンの条件を入力して「保存する」。"),
        {"items": [("クーポンコード * / 名称 *", "コードは一意で大文字で保存。"), ("割引方式 * / 割引値 *", "定額(円) / 定率(%)。"), ("利用可能な最低注文金額(税抜)", "これ未満は適用しない。"),
                   ("割引上限額", "定率のときの上限。0 は上限なし。"), ("有効期間(開始・終了)*", "期間外は適用しない。"), ("全体の利用可能回数 / 1 会員あたりの利用回数", "0 は無制限。"), ("このクーポンを有効にする", "停止するときはオフ。")], "head": "入力項目"}]),
    sec("お問い合わせ管理", [img("a17_お問い合わせ管理.png", "お問い合わせ管理", "対応状況(未対応/対応済み)で絞り込み、お問い合わせごとに対応記録を入力して「対応済みにする」。メールは送信しない。初期データにお問い合わせは無い。")]),
    sec("売上レポート", [img("a18_売上レポート.png", "売上レポート", "開始日・終了日を指定して「集計する」。売上合計・受注件数・平均客単価・日次平均売上、日別売上のグラフ、商品別売上(上位 20 件・税抜)、カテゴリ別売上(構成比付き)を表示する。キャンセル・返金は除く。"),
        {"items": [("この期間を CSV 出力", "表示中の期間で受注 CSV(受注一覧の CSV と同じ)を出力する。"), ("開始日 / 終了日", "既定は直近 30 日。")], "head": "要素"}]),
    sec("サイト設定", [img("a19_サイト設定.png", "サイト設定(管理者のみ)", "設定値(キー・説明・値)を行ごとに編集して「保存」する。変更は即座に反映される。下に設定値の意味を表示する。"),
        {"table": {"head": ["キー", "初期値", "意味"], "widths": ["40mm", "34mm", ""], "rows": [["SiteName", "Claude Store", "ヘッダー・タイトルに表示するショップ名"], ["PointEarnRate", "0.01", "ポイント付与率(1%)。割引後の税抜商品金額に対して付与"],
            ["SignupBonusPoints", "500", "会員登録時に付与するポイント"], ["AutoApproveReview", "false", "true でレビューを承認なしで公開"], ["ContactEmail", "support@example.local", "お問い合わせ窓口(表示用)"],
            ["PaymentCaptureMode", "OnShipment", "カード決済の売上確定タイミング(OnShipment=出荷時 / Immediate=注文時)"]]}}]),
]})
C.append({"title": "出力物・メッセージ", "sections": [
    sec("出力物", [{"table": {"head": ["出力物", "画面", "内容"], "widths": ["36mm", "36mm", ""], "rows": [
        ["受注 CSV", "受注一覧 / 売上レポート", "期間指定の受注を明細 1 行ごとに出力(UTF-8 BOM 付き)"], ["商品画像(SVG)", "/image/product/{id}", "商品名・カテゴリ・商品コードから生成する SVG"]]}},
        {"p": "メールは送信しない(注文確認・出荷通知・パスワードリセットは未実装)。帳票の印刷機能は無い。"}], False),
    sec("主なメッセージと対処", [{"table": {"head": ["メッセージ・状況", "原因と対処"], "widths": ["70mm", ""], "rows": [
        ["在庫・上限を超える数量はかごに入れられない旨のメッセージ", "数量を減らす。在庫は注文確定時に再確認される。"], ["クーポンが使えない旨のメッセージ", "有効期間・最低注文金額・利用回数を確認する。"],
        ["カードの拒否・残高不足・有効期限切れ・処理エラー", "注文は取り消され、かごが元に戻る。別のカードや支払方法でやり直す。"], ["出荷後はキャンセルできない", "出荷済以降は会員・管理者ともキャンセル不可(管理者は返金済のみ)。"],
        ["404 の案内", "存在しない URL、または他の会員の注文・お届け先を開こうとした。"], ["管理ログインに戻される", "権限の無い画面(サイト設定・ポイント調整は管理者のみ)を開いた、またはセッション切れ。"],
        ["入力欄の下の赤字", "必須・形式・桁数・一致などの入力エラー。表示に従って修正する。"]]}}]),
    sec("テストカード", [{"table": {"head": ["カード番号", "結果"], "widths": ["60mm", ""], "rows": [
        ["4242 4242 4242 4242", "承認"], ["5555 5555 5555 4444", "承認(Mastercard)"], ["4000 0000 0000 3220", "本人認証(3-D セキュア)が必要"], ["4000 0000 0000 0002", "カード会社が拒否"],
        ["4000 0000 0000 9995", "残高不足"], ["4000 0000 0000 0069", "有効期限切れ"], ["4000 0000 0000 0119", "処理エラー"]]}},
        {"p": "疑似決済会社 SandboxPay のテスト番号(SandboxPaymentProcessor・設計書による)。実際の資金は動かない。"}]),
]})
json.dump(fs, open(os.path.join(OUT, "機能説明書.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# ============================== システム仕様書 ==============================
ss = {"system": SYS, "doc": "システム仕様書", "subtitle": SUB, "out": "../システム仕様書.pdf", "cover": COVER, "chapters": []}
S = ss["chapters"]
S.append({"title": "システム概要", "sections": [
    sec("目的と範囲", [{"p": "ローカル環境で動作検証を行うための製品販売 Web サイト。購入者向けショップ(/)と管理画面(/admin)を 1 つの ASP.NET Core アプリで提供し、専用の SQL Server LocalDB インスタンスにデータを保持する。決済は PSP 非依存の IPaymentGateway と同梱の疑似決済会社で実装する。"},
        {"items": [("範囲", "カタログ・かご・注文・決済(カード/3-D セキュア/コンビニ/銀行振込/代引)・会員・レビュー・お問い合わせ・管理画面一式・売上集計・CSV。"),
                   ("対象外", "実在の決済代行会社・カードネットワークへの接続、メール送信、配送業者連携(追跡番号は手入力)、商品画像のアップロード、ポイント有効期限、明細単位の一部返金、多言語・多通貨、かご投入時の在庫予約。"),
                   ("前提", "Windows 上の単一プロセス(dotnet run)。単一利用者での検証を想定するが、在庫引き当ては条件付き UPDATE とトランザクションで多重実行でも負にならない。既存の .\\SQLEXPRESS や MSSQLLocalDB には接続しない。")], "head": "区分"}], False),
    sec("利用者", [{"table": {"head": ["区分", "認証スキーム / ポリシー", "権限"], "widths": ["30mm", "56mm", ""], "rows": [
        ["未ログイン", "―", "閲覧・かご・お問い合わせ"], ["会員", "CustomerAuth(Cookie ecshop.customer)/ CustomerOnly", "注文・マイページ・レビュー"],
        ["運用担当", "AdminAuth(Cookie ecshop.admin)/ AdminOnly", "管理画面(サイト設定・ポイント調整を除く)"], ["管理者", "AdminAuth + クレーム AdminRole=Administrator / AdministratorOnly", "管理画面すべて"]]}}]),
]})
S.append({"title": "システム構成", "sections": [
    sec("構成図", [{"diagram": """<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 780 280' width='100%' font-family='Meiryo UI, sans-serif' font-size='11'>
<defs><marker id='b' markerWidth='8' markerHeight='8' refX='7' refY='4' orient='auto'><path d='M0,0 L8,4 L0,8 z' fill='#52606d'/></marker></defs>
<rect x='10' y='30' width='110' height='50' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='65' y='52' text-anchor='middle'>購入者</text><text x='65' y='68' text-anchor='middle'>ブラウザー /</text>
<rect x='10' y='110' width='110' height='50' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='65' y='132' text-anchor='middle'>管理者</text><text x='65' y='148' text-anchor='middle'>ブラウザー /admin</text>
<rect x='160' y='15' width='420' height='250' rx='8' fill='#f7faf9' stroke='#1b7a5a'/><text x='172' y='34' font-weight='bold'>EcShop.Web(ASP.NET Core 10 MVC / Kestrel)</text>
<rect x='175' y='45' width='190' height='92' rx='5' fill='#e4f2ed' stroke='#1b7a5a'/><text x='185' y='63'>Controllers(購入者)</text><text x='185' y='80'>Home / Products / Cart / Checkout</text><text x='185' y='96'>Account / Image / Payments</text><text x='185' y='112'>SandboxPsp(/sandbox-psp/v1)</text><text x='185' y='128'>Areas/Admin(12 コントローラー)</text>
<rect x='375' y='45' width='190' height='92' rx='5' fill='#e4f2ed' stroke='#1b7a5a'/><text x='385' y='63'>Razor Views / ViewModels</text><text x='385' y='80'>Infrastructure: 認証 2 スキーム</text><text x='385' y='96'>CartCookieAccessor</text><text x='385' y='112'>LayoutDataFilter</text>
<rect x='175' y='148' width='390' height='105' rx='5' fill='#e4f2ed' stroke='#1b7a5a'/><text x='185' y='166' font-weight='bold'>EcShop.Core</text><text x='185' y='184'>Services: Catalog / Cart / Checkout / Account / Admin / Settings / Payment</text>
<text x='185' y='201'>Pricing: PricingCalculator   Common: OrderWorkflow / PasswordHasher</text><text x='185' y='218'>Payments: IPaymentGateway / SandboxPaymentGateway / RestPaymentGateway</text><text x='185' y='235'>SandboxPaymentProcessor / CardValidator / WebhookSignature</text><text x='185' y='250'>Data: EcShopDbContext(EF Core 10)/ DataSeeder / Migrations</text>
<rect x='620' y='150' width='150' height='70' rx='6' fill='#eef3fb' stroke='#1e5aa8'/><text x='695' y='172' text-anchor='middle'>SQL Server LocalDB</text><text x='695' y='190' text-anchor='middle'>(localdb)\\EcShop</text><text x='695' y='208' text-anchor='middle'>EcShopDb(25 テーブル)</text>
<line x1='120' y1='55' x2='158' y2='70' stroke='#52606d' marker-end='url(#b)'/><line x1='120' y1='135' x2='158' y2='110' stroke='#52606d' marker-end='url(#b)'/>
<line x1='565' y1='190' x2='618' y2='190' stroke='#52606d' marker-end='url(#b)'/><text x='570' y='182' font-size='10'>EF Core</text>
<rect x='620' y='40' width='150' height='70' rx='6' fill='#fff8e1' stroke='#d9a400'/><text x='695' y='62' text-anchor='middle'>(rest 接続時)</text><text x='695' y='80' text-anchor='middle'>HTTP で /sandbox-psp</text><text x='695' y='98' text-anchor='middle'>Webhook 署名付き通知</text>
</svg>""", "cap": "システム構成", "desc": "ブラウザーから Kestrel 上の EcShop.Web にアクセスし、業務処理は EcShop.Core のサービスが EF Core で SQL Server LocalDB を読み書きする。決済は既定でプロセス内の疑似決済会社を呼び、rest 設定時は同じアプリの /sandbox-psp API を HTTP で呼ぶ。"}], False),
    sec("技術スタック", [{"table": {"head": ["区分", "採用技術・版"], "widths": ["36mm", ""], "rows": [
        ["実行基盤", ".NET 10(net10.0)。設計書では SDK 10.0.401 で開発"], ["Web", "ASP.NET Core 10 MVC(Razor View、サーバーレンダリング)。Bootstrap・jQuery 等の外部ライブラリは不使用(独自 CSS・素の JavaScript)"],
        ["データアクセス", "Entity Framework Core 10.0.12(SqlServer / Relational / Design)。マイグレーション 2 本(InitialCreate、AddPaymentIntegration)"],
        ["認証", "Cookie 認証 2 スキーム(ASP.NET Core Identity は不使用)"], ["パスワード", "Microsoft.AspNetCore.Cryptography.KeyDerivation 10.0.12(PBKDF2)"],
        ["依存の上書き", "System.Security.Cryptography.Pkcs 10.0.13(推移的依存の脆弱性対策)"], ["データベース", "SQL Server 2025 Express LocalDB 17.0(専用インスタンス EcShop)"],
        ["テスト", "xUnit 2.9.3、Microsoft.NET.Test.Sdk 17.14.1、coverlet.collector 6.0.4"]]}}]),
    sec("ソリューション・フォルダー構成", [{"code": """ec-web-shop/
├─ EcShop.slnx
├─ setup-database.cmd / start.cmd / reset-database.cmd / run-tests.cmd
├─ db/01_schema.sql               EF マイグレーションから生成した冪等スクリプト
├─ docs/設計書.html, 操作手順書.html
├─ src/EcShop.Core/               業務層・データ層
│   ├─ Entities/                  Catalog.cs / Customers.cs / Sales.cs / Payments.cs
│   ├─ Enums/                     Enums.cs / PaymentEnums.cs
│   ├─ Pricing/PricingCalculator.cs
│   ├─ Payments/                  PaymentContracts / PaymentOptions / PaymentGatewayRegistry / SandboxPaymentGateway
│   │                             RestPaymentGateway / SandboxPaymentProcessor / CardValidator / WebhookSignature
│   ├─ Common/                    OrderWorkflow / PasswordHasher / ServiceResult / PagedResult
│   ├─ Data/                      EcShopDbContext / EcShopDbOptions / EcShopDbContextFactory / DataSeeder / Migrations
│   └─ Services/                  Catalog / Cart / Checkout / Account / Admin / Settings / Payment
├─ src/EcShop.Web/                表示層・制御層
│   ├─ Program.cs, appsettings*.json, Properties/launchSettings.json
│   ├─ Controllers/               Home / Products / Cart / Checkout / Account / Image / Payments / SandboxPsp
│   ├─ Areas/Admin/Controllers/   Auth / Dashboard / Orders / Products / Payments / MasterControllers
│   ├─ Areas/Admin/Views/, Views/ Razor ビュー
│   ├─ ViewModels/StoreViewModels.cs, Infrastructure/(Auth / CartCookieAccessor / LayoutDataFilter)
│   └─ wwwroot/css/site.css, js/site.js
└─ tests/EcShop.Tests/            xUnit 128 件"""}]),
]})
funcs = [("F-01", "トップ", "HomeController.Index / CatalogService"), ("F-02", "商品検索・一覧", "ProductsController.Index"), ("F-03", "商品詳細", "ProductsController.Details"),
    ("F-04", "かご", "CartController / CartService"), ("F-05", "会員登録", "AccountController.Register / AccountService"), ("F-06", "ログイン/ログアウト", "AccountController.Login/Logout(かご統合)"),
    ("F-07", "注文手続き", "CheckoutController.Index/Recalculate"), ("F-08", "注文確認・確定", "CheckoutController.Confirm/Place / CheckoutService.PlaceOrderAsync"), ("F-09", "注文履歴・詳細", "AccountController.Orders/OrderDetail"),
    ("F-10", "注文キャンセル", "AccountController.CancelOrder"), ("F-11", "お気に入り", "AccountController.Favorites/ToggleFavorite"), ("F-12", "ポイント履歴", "AccountController.Points"),
    ("F-13", "お届け先管理", "AccountController.Addresses/AddressEdit/AddressDelete"), ("F-14", "会員情報変更", "AccountController.Profile"), ("F-15", "パスワード変更", "AccountController.Password"),
    ("F-16", "レビュー投稿", "ProductsController.Review"), ("F-17", "お問い合わせ", "HomeController.Contact"), ("F-18", "ご利用ガイド", "HomeController.Guide"),
    ("F-19", "カード決済", "PaymentService / IPaymentGateway"), ("F-20", "3-D セキュア", "PaymentsController.ThreeDSecure"), ("F-21", "コンビニ払い", "PaymentService(払込票・Webhook)"), ("F-22", "お支払い状況", "_PaymentStatus 部分ビュー"),
    ("A-01", "ダッシュボード", "Admin/DashboardController / AdminService"), ("A-02", "受注検索", "Admin/OrdersController.Index"), ("A-03", "受注詳細", "Admin/OrdersController.Details"),
    ("A-04", "ステータス変更", "Admin/OrdersController.ChangeStatus / OrderWorkflow"), ("A-05", "受注 CSV", "Admin/OrdersController.ExportCsv"), ("A-06", "商品一覧", "Admin/ProductsController.Index"),
    ("A-07", "商品登録・編集", "Admin/ProductsController.Edit"), ("A-08", "公開切替", "Admin/ProductsController.TogglePublish"), ("A-09", "在庫入出庫", "Admin/ProductsController.Stock"),
    ("A-10", "カテゴリ管理", "CategoriesController"), ("A-11", "会員管理", "CustomersController.Index/Details/ToggleActive"), ("A-12", "ポイント調整", "CustomersController.AdjustPoints(AdministratorOnly)"),
    ("A-13", "クーポン管理", "CouponsController"), ("A-14", "レビュー管理", "ReviewsController"), ("A-15", "お問い合わせ管理", "InquiriesController"), ("A-16", "売上レポート", "ReportsController"),
    ("A-17", "サイト設定", "SettingsController(AdministratorOnly)"), ("A-18", "決済一覧", "Admin/PaymentsController.Index"), ("A-19", "決済操作", "Admin/PaymentsController.Capture/Void/Refund"),
    ("A-20", "決済ログの照会", "受注詳細の決済パネル"), ("A-21", "決済通知ログ", "Admin/PaymentsController.Webhooks"), ("A-22", "入金通知の送信(検証用)", "Admin/PaymentsController.SimulateSlipPaid")]
S.append({"title": "機能仕様", "sections": [
    sec("機能一覧", [{"p": "機能 ID は設計書(docs/設計書.html)の F-01〜F-22(購入者)・A-01〜A-22(管理)に合わせた。"},
        {"table": {"head": ["ID", "機能", "実装"], "widths": ["14mm", "40mm", ""], "rows": [list(x) for x in funcs]}}], False),
    sec("注文確定の処理", [{"p": "CheckoutService.PlaceOrderAsync は次をすべて 1 つの DB トランザクションで行い、途中で失敗したら全体を取り消す。"},
        {"ul": ["事前検証: 会員・配送方法・支払方法の存在、かごが空でないこと、在庫と上限数の再確認。クーポンの再検証。", "金額計算(PricingCalculator、7.1 節)。",
                "注文番号の採番 yyyyMMdd-連番 4 桁(当日の最大番号 + 1、OrderNo は一意)。", "Orders・OrderItems・OrderStatusHistories(受付)の登録。商品名・単価・税率・配送/支払方法名は注文側に複写する。",
                "在庫の引き当て: UPDATE Products SET StockQty = StockQty − @qty WHERE Id = @id AND StockQty >= @qty。更新 0 件なら在庫不足でロールバック。StockTransactions(出庫)を記録。",
                "ポイントの利用・付与と PointTransactions の記録。", "クーポンの消し込み: UPDATE Coupons SET UsedCount = UsedCount + 1 WHERE … AND (UsageLimit = 0 OR UsedCount < UsageLimit)。0 件なら上限到達でロールバック。CouponRedemptions を登録。",
                "かごの明細を削除。", "コミット後に決済(カード与信 / 払込票発行)を行い、失敗したら注文を取り消して在庫・ポイント・クーポンを戻し、かごを復元する。"]}]),
    sec("キャンセル・返金の戻し処理", [{"ul": ["明細ごとに在庫を戻し StockTransactions に「返品・キャンセル戻し」を記録。", "付与済みポイントを取り消し(残高は 0 で下限)、利用ポイントを返還。",
        "クーポンの UsedCount を 1 減らし CouponRedemptions の行を削除。", "OrderStatusHistories に遷移を記録。", "決済: 与信済なら取消、売上確定済なら全額返金。決済代行会社との通信を DB 更新より前に行い、失敗したらステータスを変えない。"]}]),
    sec("かご", [{"ul": ["識別: ログイン済みは会員 ID、未ログインは Cookie ecshop.cart の GUID(HttpOnly・SameSite=Lax・30 日)。", "投入時の検証: 公開商品であること、合算後の数量が MaxOrderQty 以下かつ StockQty 以下。満たさなければ理由を返しかごは変えない。",
        "ログイン・登録時に未ログインのかごを会員のかごへ統合(同一商品は数量合算、上限・在庫で切り詰め)し、未ログイン側と Cookie を破棄。", "単価はかごに保持せず、表示・確定時に商品マスタから取り直す。"]}]),
    sec("在庫・ポイント・クーポン・レビュー", [{"table": {"head": ["領域", "仕様"], "widths": ["28mm", ""], "rows": [
        ["在庫", "新規登録の初期在庫=入庫、注文確定=出庫(負数)、キャンセル・返金=戻し(正数)、管理画面の入出庫=入庫/棚卸調整/返品戻し。適用後在庫が負になる操作は拒否。既存商品の在庫数は編集画面で直接変更できない。"],
        ["ポイント", "1 ポイント = 1 円。付与率 PointEarnRate(初期 0.01)、対象は割引後の税抜商品金額(送料・手数料は対象外)。登録時に SignupBonusPoints(初期 500)。有効期限なし。全増減を適用後残高つきで記録。"],
        ["クーポン", "判定順: 存在して有効 → 有効期間内 → 全体の利用回数 < 上限(0 は無制限) → 商品計(税抜) ≧ 最低注文金額 → 会員の利用実績 < 1 人あたり上限。かご・注文手続き・確定のすべてで判定し、かごでは試算のみ。"],
        ["レビュー", "その商品を含む注文(キャンセル以外)を持つ会員のみ、1 会員 1 商品 1 件。初期は承認待ち、AutoApproveReview=true なら即公開。平均評価・件数は公開済みのみで集計。"]]}}]),
]})
S.append({"title": "画面仕様", "sections": [
    sec("画面一覧", [{"table": {"head": ["画面 ID", "画面名", "URL", "ビュー"], "widths": ["16mm", "44mm", "56mm", ""], "rows":
        [[a, b, c, v] for (a, b, c, _), v in zip(cust, ["Home/Index", "Products/Index", "Products/Details", "Cart/Index", "Account/Login", "Account/Register", "Home/Guide", "Home/Contact", "Home/Status",
            "Checkout/Index", "Checkout/Confirm", "Checkout/Complete", "Payments/ThreeDSecure", "Account/Index", "Account/Orders", "Account/OrderDetail", "Account/Favorites", "Account/Points",
            "Account/Addresses", "Account/AddressEdit", "Account/Profile", "Account/Password"])]
        + [[a, b, c, v] for (a, b, c, _), v in zip(adm, ["Admin/Auth/Login", "Admin/Dashboard/Index", "Admin/Orders/Index", "Admin/Orders/Details(+_PaymentPanel)", "Admin/Payments/Index", "Admin/Payments/Webhooks",
            "Admin/Products/Index", "Admin/Products/Edit", "Admin/Categories/Index", "Admin/Categories/Edit", "Admin/Reviews/Index", "Admin/Customers/Index", "Admin/Customers/Details", "Admin/Coupons/Index",
            "Admin/Coupons/Edit", "Admin/Inquiries/Index", "Admin/Reports/Index", "Admin/Settings/Index"])]}},
        {"p": "共通レイアウト: Views/Shared/_Layout.cshtml(購入者)、Areas/Admin/Views/Shared/_AdminLayout.cshtml(管理)。部分ビュー: _ProductCard、_Stars、_Pager、_PriceSummary(試算)、_OrderAmounts(確定金額)、_PaymentStatus、_MyPageNav。Home/Error・Shared/Error は本番相当環境の例外画面。"}], False),
    sec("入力項目の検証規則", [{"table": {"head": ["フォーム", "規則(DataAnnotations)"], "widths": ["36mm", ""], "rows": [
        ["ログイン", "メールアドレス必須・形式、パスワード必須"], ["会員登録", "メール必須・形式・120 字、パスワード必須・8〜100 字、確認必須・一致、氏名必須・60 字、フリガナ 60・電話 20・郵便 8・都道府県 10・市区町村 60・番地/建物 100 字、利用規約の同意必須"],
        ["パスワード変更", "現在必須、新しいパスワード必須・8〜100 字、確認必須・一致"], ["注文手続き", "お届け先氏名必須・60 字、電話 20、郵便番号必須・8、都道府県必須・10、市区町村必須・60、番地必須・100、建物 100、配送方法・支払方法必須(1 以上)、クーポン 30 字、利用ポイント 0 以上、備考 500 字。カード番号 25・セキュリティコード 4・名義 60 字"],
        ["お問い合わせ", "お名前必須・60、メール必須・形式・120、件名必須・120、内容必須・2000"], ["レビュー", "評価 1〜5、タイトル必須・80、本文必須・1000"]]}},
        {"p": "業務的な妥当性(在庫・上限・クーポン条件・状態遷移)はサービス層で再検証し、DB の一意制約・CHECK 制約でも担保する。更新を伴う POST はすべて ValidateAntiForgeryToken を付ける(Webhook 受信を除く)。"}]),
]})
dsecs = [sec("テーブル一覧", [{"p": "DB は EcShopDb(専用インスタンス (localdb)\\EcShop)。EF Core のマイグレーションで作成し、db/01_schema.sql は同じ内容の冪等スクリプト。金額は decimal(18,2)、税率は decimal(5,4)。Products・Orders・Payments に rowversion を持つ。削除は原則行わず、会員は IsActive、商品は IsPublished で無効化する。"},
    {"table": {"head": ["No", "テーブル", "名称", "列数"], "widths": ["10mm", "50mm", "", "14mm"], "rows": [[i, t, TJ[t], len(tables[t]["cols"])] for i, t in enumerate(order, 1)]}}], False)]
for t in order:
    v = tables[t]
    blocks = [{"table": {"head": ["列名", "型", "NULL", "キー", "説明"], "widths": ["38mm", "28mm", "12mm", "34mm", ""], "rows": v["cols"]}}]
    extra = [c for c in v["cons"] if not c.startswith("[PK_")]
    ix = uniq.get(t, [])
    if extra or ix:
        rows = [["制約", re.match(r"\[(\w+)\]", c).group(1), re.sub(r"^\[\w+\] ", "", c)] for c in extra] + [[k, n, cs] for k, n, cs in ix]
        blocks.append({"table": {"head": ["種類", "名前", "定義"], "widths": ["20mm", "62mm", ""], "rows": rows}})
    dsecs.append(sec(f"{t}({TJ[t]})", blocks, False))
dsecs.append(sec("区分値", [{"table": {"head": ["区分", "値と意味"], "widths": ["40mm", ""], "rows": [
    ["OrderStatus", "10 受付 / 20 入金確認済 / 30 出荷準備中 / 40 出荷済 / 50 完了 / 90 キャンセル / 95 返金済"], ["StockTransactionType", "1 入庫 / 2 出庫(注文引き当て) / 3 返品・キャンセル戻し / 4 棚卸調整"],
    ["PointTransactionType", "1 購入付与 / 2 利用 / 3 キャンセル返還 / 4 手動調整(付与取消を含む)"], ["DiscountType", "1 定額(円) / 2 定率(%)"], ["ReviewStatus", "0 承認待ち / 1 公開 / 2 非公開"],
    ["AdminRole", "1 Staff / 9 Administrator"], ["PaymentType", "1 カード / 2 コンビニ払い / 3 銀行振込 / 4 代金引換"],
    ["PaymentStatus", "0 決済不要 / 10 未決済 / 15 本人認証待ち / 20 入金待ち / 30 与信済 / 40 売上確定 / 50 一部返金 / 60 返金済 / 70 与信取消 / 90 決済失敗 / 95 期限切れ"],
    ["PaymentTransactionType", "1 与信 / 2 売上確定 / 3 与信取消 / 4 返金 / 5 本人認証 / 6 通知受信 / 7 払込票発行"], ["PaymentCaptureMode", "0 出荷時に確定(OnShipment) / 1 注文時に即時確定(Immediate)"],
    ["ProductSort", "0 おすすめ順 / 1 新着順 / 2 価格が安い順 / 3 価格が高い順 / 4 評価が高い順"]]}}], False))
S.append({"title": "データ仕様", "sections": dsecs})
S.append({"title": "外部インターフェース", "sections": [
    sec("ルート一覧(購入者向け)", [{"table": {"head": ["メソッド", "パス", "処理", "主な入力"], "widths": ["18mm", "56mm", "40mm", ""], "rows": [
        ["GET", "/", "トップ", "―"], ["GET", "/products", "商品一覧", "keyword, categoryId, minPrice, maxPrice, inStockOnly, sort, page"], ["GET", "/products/details/{id}", "商品詳細", "id"],
        ["POST", "/products/review", "レビュー投稿(会員)", "ProductId, Rating, Title, Body"], ["GET", "/image/product/{id}", "商品画像(SVG)", "id"], ["GET", "/cart", "かご", "couponCode"],
        ["POST", "/cart/add", "かごへ投入", "productId, quantity, returnUrl"], ["POST", "/cart/update", "数量変更", "cartItemId, quantity"], ["POST", "/cart/remove", "明細削除", "cartItemId"],
        ["POST", "/cart/clear", "かごを空にする", "―"], ["POST", "/cart/applycoupon", "クーポン試算", "couponCode"], ["GET", "/checkout", "注文手続き(会員)", "―"],
        ["POST", "/checkout/recalculate", "金額の再計算", "CheckoutForm"], ["POST", "/checkout/confirm", "確認画面", "CheckoutForm"], ["POST", "/checkout/place", "注文確定", "CheckoutForm + カード情報"],
        ["GET", "/checkout/complete/{id}", "注文完了", "id"], ["GET/POST", "/account/login", "ログイン", "Email, Password, ReturnUrl"], ["POST", "/account/logout", "ログアウト", "―"],
        ["GET/POST", "/account/register", "会員登録", "RegisterViewModel"], ["GET", "/account", "マイページ", "―"], ["GET", "/account/orders", "注文履歴", "page"], ["GET", "/account/orderdetail/{id}", "注文詳細", "id"],
        ["POST", "/account/cancelorder", "注文キャンセル", "id, reason"], ["GET", "/account/favorites", "お気に入り", "―"], ["POST", "/account/togglefavorite", "お気に入り登録/解除", "productId, returnUrl"],
        ["GET", "/account/points", "ポイント履歴", "―"], ["GET", "/account/addresses", "お届け先一覧", "―"], ["GET/POST", "/account/addressedit[/{id}]", "お届け先の追加・編集", "CustomerAddress"],
        ["POST", "/account/addressdelete", "お届け先削除", "id"], ["GET/POST", "/account/profile", "会員情報変更", "RegisterViewModel(メール以外)"], ["GET/POST", "/account/password", "パスワード変更", "ChangePasswordViewModel"],
        ["GET", "/home/guide", "ご利用ガイド", "―"], ["GET/POST", "/home/contact", "お問い合わせ", "Name, Email, Subject, Body"], ["GET", "/home/error", "例外画面(本番相当)", "―"], ["GET", "/home/status/{code}", "状態コードの案内", "code"],
        ["GET/POST", "/payments/3ds/{token}", "3-D セキュア", "token, approved"], ["POST", "/payments/webhook/{provider}", "決済通知の受信(認証なし・署名検証)", "本文、X-Sandboxpay-Signature"]]}}], False),
    sec("ルート一覧(管理画面)", [{"table": {"head": ["メソッド", "パス", "処理", "主な入力"], "widths": ["18mm", "56mm", "40mm", ""], "rows": [
        ["GET/POST", "/admin/auth/login", "管理ログイン", "loginId, password, returnUrl"], ["POST", "/admin/auth/logout", "ログアウト", "―"], ["GET", "/admin", "ダッシュボード", "―"],
        ["GET", "/admin/orders", "受注一覧", "keyword, status, from, to, page"], ["GET", "/admin/orders/details/{id}", "受注詳細", "id"], ["POST", "/admin/orders/changestatus", "ステータス変更", "id, to, note, trackingNo"],
        ["POST", "/admin/orders/note", "管理メモ", "id, adminNote"], ["GET", "/admin/orders/exportcsv", "受注 CSV", "from, to"], ["GET", "/admin/products", "商品一覧", "keyword, categoryId, published, page"],
        ["GET/POST", "/admin/products/edit[/{id}]", "商品登録・編集", "Product"], ["POST", "/admin/products/togglepublish", "公開切替", "id, published, returnUrl"], ["POST", "/admin/products/stock", "在庫入出庫", "id, quantity, type, note"],
        ["GET", "/admin/categories", "カテゴリ一覧", "―"], ["GET/POST", "/admin/categories/edit[/{id}]", "カテゴリ登録・編集", "Category"], ["POST", "/admin/categories/delete", "カテゴリ削除", "id"],
        ["GET", "/admin/customers", "会員一覧", "keyword, page"], ["GET", "/admin/customers/details/{id}", "会員詳細", "id"], ["POST", "/admin/customers/toggleactive", "有効/無効", "id, active"],
        ["POST", "/admin/customers/adjustpoints", "ポイント調整(Administrator)", "id, points, note"], ["GET", "/admin/coupons", "クーポン一覧", "―"], ["GET/POST", "/admin/coupons/edit[/{id}]", "クーポン登録・編集", "Coupon"],
        ["GET", "/admin/reviews", "レビュー一覧", "status"], ["POST", "/admin/reviews/setstatus", "公開状態変更", "id, status, filter"], ["GET", "/admin/inquiries", "お問い合わせ一覧", "handled"],
        ["POST", "/admin/inquiries/handle", "対応記録", "id, replyNote"], ["GET", "/admin/reports", "売上レポート", "from, to"], ["GET", "/admin/settings", "サイト設定(Administrator)", "―"],
        ["POST", "/admin/settings/save", "設定保存(Administrator)", "key, value"], ["GET", "/admin/payments", "決済一覧", "keyword, status, type, page"], ["GET", "/admin/payments/webhooks", "決済通知ログ", "―"],
        ["POST", "/admin/payments/capture", "売上確定", "orderId"], ["POST", "/admin/payments/void", "与信取消", "orderId"], ["POST", "/admin/payments/refund", "返金", "orderId, amount, reason"],
        ["POST", "/admin/payments/simulateslippaid", "入金通知の送信(検証用)", "orderId"]]}}], False),
    sec("疑似決済会社 REST API(/sandbox-psp/v1)", [{"p": "共通ヘッダー Authorization: Bearer {ApiKey}(不一致は 401)、Idempotency-Key。成功は 200、決済の拒否・失敗は 402。応答は id・transaction_id・status・code・message・action_url・amount・expires_at・card{brand,last4}・slip の共通形式。"},
        {"table": {"head": ["メソッド", "パス", "用途", "主な本文"], "widths": ["16mm", "56mm", "26mm", ""], "rows": [
            ["POST", "/v1/payments", "与信", "order_no, amount, capture, card{number, exp_month, exp_year, cvc}"], ["POST", "/v1/payments/{id}/capture", "売上確定", "amount"],
            ["POST", "/v1/payments/{id}/void", "与信取消", "(なし)"], ["POST", "/v1/payments/{id}/refund", "返金", "amount, reason"], ["POST", "/v1/slips", "払込票発行", "order_no, amount, customer_name, expires_at"],
            ["POST", "/v1/three-d-secure/confirm", "本人認証の結果", "token, approved"]]}}]),
    sec("決済通知(Webhook)", [{"table": {"head": ["項目", "内容"], "widths": ["30mm", ""], "rows": [
        ["受信 URL", "POST /payments/webhook/{provider}(認証なし)"], ["署名", "X-Sandboxpay-Signature ヘッダー。本文と共有シークレットの HMAC-SHA256(16 進小文字)"],
        ["検証", "署名不一致は反映せず記録だけ残して 400"], ["二重受信", "(ProviderCode, EventId) の一意制約で 1 回だけ処理。再送時は行を増やさない"],
        ["対応する通知", "payment.captured(入金)/ payment.failed / payment.expired"], ["入金時の処理", "決済を売上確定にし、注文を受付 → 入金確認済へ進める"]]}}]),
]})
S.append({"title": "処理仕様", "sections": [
    sec("金額計算(PricingCalculator)", [{"code": """1 商品計(税抜)   = Σ(税抜単価 × 数量)            … 数量 0 以下は無視
2 クーポン割引     = 定額: 設定額 / 定率: floor(商品計 × 率)、上限額で頭打ち、商品計を超えない、最低注文金額未満は 0
3 割引の按分       = 税率ごとの金額比で floor(割引 × 区分金額 ÷ 商品計)、端数は最大の区分に寄せる(合計は必ず一致)
4 消費税           = 区分ごとに floor((区分の税抜額 − 按分割引額) × 税率)、0.08 以下を Tax8、それ以外を Tax10
5 割引後の税込金額 = 商品計 − 割引 + 消費税合計
6 送料             = 無料閾値があり 5 ≧ 閾値なら 0、そうでなければ配送方法の送料
7 決済手数料       = 支払方法の手数料(税込)
8 利用ポイント     = max(0, 希望) を 保有残高 と「ポイント利用前の請求額」の小さい方まで切り詰め
9 請求金額         = 5 + 送料 + 手数料 − 利用ポイント
10 付与ポイント    = floor((商品計 − 割引) × 付与率)      … 送料・手数料は対象外"""},
        {"p": "カート画面・注文確認・注文確定のすべてがこの 1 か所を通るため、表示額と請求額は一致する。設計書の計算例(商品 26,380 円・SPRING10・代引・ポイント 1,200 利用 → 請求 25,217 円・付与 237 pt)はテストと実機の双方で確認済みと記載されている。"}], False),
    sec("注文ステータスの遷移", [{"table": {"head": ["現在", "遷移できる先", "備考"], "widths": ["28mm", "60mm", ""], "rows": [
        ["受付", "入金確認済 / 出荷準備中 / キャンセル", "会員もキャンセル可"], ["入金確認済", "出荷準備中 / キャンセル / 返金済", "会員もキャンセル可"], ["出荷準備中", "出荷済 / キャンセル / 返金済", "会員もキャンセル可"],
        ["出荷済", "完了 / 返金済", "キャンセル不可"], ["完了", "返金済", "―"], ["キャンセル / 返金済", "(終端)", "―"]]}},
        {"p": "OrderWorkflow.NextStatuses を管理画面の選択肢生成と更新処理の両方が参照し、画面に出ない遷移を直接 POST しても拒否する。売上集計の対象は入金確認済・出荷準備中・出荷済・完了。"}], False),
    sec("決済の状態と注文との連動", [{"table": {"head": ["注文の操作", "決済側の処理"], "widths": ["40mm", ""], "rows": [
        ["注文確定(カード)", "与信(未決済 → 与信済、即時売上設定なら売上確定)。要認証なら本人認証待ち → 3-D セキュア画面"], ["注文確定(コンビニ)", "払込票発行(未決済 → 入金待ち)、期限は SlipExpiryDays 日"],
        ["受付 → 入金確認済", "銀行振込・代引のときだけ入金を記録(カード・コンビニは決済代行会社の結果に従う)"], ["出荷準備中 → 出荷済", "与信済のカードを売上確定(PaymentCaptureMode=OnShipment のとき)"],
        ["出荷済 → 完了", "代引は回収済みとして記録"], ["→ キャンセル / 返金済", "与信済なら取消、売上確定済なら全額返金"]]}},
        {"p": "冪等キーは auth-{注文番号}-{試行回数} の形で与信要求に付け、同じキーの再要求には同じ応答を返す(SandboxGatewayRecords.LastResponseJson)。売上確定は与信済、返金は売上確定済のときだけ受け付ける。"}]),
    sec("カード検査(CardValidator)", [{"ul": ["Luhn の検査数字。不一致は invalid_number。", "ブランド判定: VISA / Mastercard / AMEX / JCB / Diners。対応外は unsupported_brand。", "有効期限は当月末まで有効。", "セキュリティコードの桁数をブランドごとに検査(不一致は invalid_cvc)。"]}]),
    sec("初期データ(DataSeeder)", [{"p": "起動時(DataSeeder.InitializeAsync)にマイグレーションを適用し、Products が 0 件のときだけ初期データを投入する(設定・配送方法・支払方法・管理者はそれぞれ不足分だけ追加)。続けて、決済レコードの無い注文に支払方法と注文状態から決済レコードを補う(BackfillMissingPaymentsAsync、決済連携追加前の DB 向け)。"},
        {"table": {"head": ["種別", "件数・内容"], "widths": ["30mm", ""], "rows": [["カテゴリ", "19(大分類 5 + 小分類 14)"], ["商品", "47(10% と 8% が混在、参考価格・在庫 0・在庫僅少を含む)"], ["会員", "3(ポイント・住所帳あり)"],
            ["管理者", "2(admin=Administrator、staff=Staff)"], ["受注", "45(直近 60 日に分散、7 種のステータス)と決済 45"], ["レビュー", "11(公開 9・承認待ち 2)"],
            ["配送方法", "通常配送 660 円(税込 10,000 円以上無料・3 日)/ お急ぎ便 1,100 円(1 日)/ クール便 1,320 円(2 日)"], ["支払方法", "クレジットカード 0 円 / 銀行振込 0 円 / 代金引換 330 円 / コンビニ払い 220 円"],
            ["クーポン", "WELCOME500(500 円・税抜 3,000 円以上・1 人 1 回)/ SPRING10(10%・上限 3,000 円・税抜 10,000 円以上・全体 200 回・1 人 2 回)/ EXPIRED1000(期限切れ検証用)"]]}},
        {"p": "件数は設計書の記載による。撮影用 DB でも商品 47・会員 3・受注 45・決済 45 を確認した。"}]),
]})
S.append({"title": "非機能", "sections": [
    sec("セキュリティ", [{"table": {"head": ["観点", "対策"], "widths": ["32mm", ""], "rows": [
        ["カード情報", "カード番号とセキュリティコードは DB・通信ログ・画面に保存しない。保持はブランドと下 4 桁のみ。通信ログ(RequestJson)はカード番号を含まない形にしてから保存"],
        ["パスワード", "PBKDF2(HMAC-SHA256、210,000 回、ソルト 16 バイト、出力 32 バイト)を PBKDF2$反復回数$ソルト$ハッシュ で保存。照合は FixedTimeEquals"],
        ["認証", "Cookie 2 スキーム(HttpOnly)。会員 14 日・管理 8 時間のスライド期限。毎リクエスト OnValidatePrincipal で実在と IsActive を確認し、無効化で即失効"],
        ["認可", "ポリシー CustomerOnly / AdminOnly / AdministratorOnly。サイト設定・ポイント調整は AdministratorOnly(メニュー非表示に加えてアクション側でも認可)"],
        ["CSRF", "更新系 POST に ValidateAntiForgeryToken(Webhook 受信は IgnoreAntiforgeryToken + 署名検証)"], ["他人のデータ", "注文・お届け先は Id と CustomerId の両方で問い合わせ、他会員のものは 404"],
        ["SQL インジェクション", "EF Core のパラメーター化。生 SQL は ExecuteSqlInterpolated の自動パラメーター化"], ["XSS", "Razor の HTML エンコード。Html.Raw は不使用。SVG 生成も HtmlEncode"],
        ["オープンリダイレクト", "戻り先 URL は Url.IsLocalUrl で検証"], ["決済 API・通知", "API キー(Bearer)、Webhook は HMAC-SHA256 署名と通知 ID の一意制約"],
        ["未実装", "ログイン試行回数の制限、二要素認証、パスワードリセット、CSP ヘッダー、HTTPS の強制(開発時は HTTP)"]]}}], False),
    sec("エラー処理・ログ", [{"ul": ["開発環境は詳細例外ページ、それ以外は /home/error と HSTS・HTTPS リダイレクト。", "状態コード(404 等)は /home/status/{code} で案内(UseStatusCodePagesWithReExecute)。",
        "処理結果は TempData(Success / Error / Info)でリダイレクト先に引き継いで表示。", "ログは ASP.NET Core 標準のロガー(既定 Information、Microsoft.AspNetCore と EF のコマンドは Warning)。操作履歴は注文状態遷移・在庫・ポイント・決済のやり取りとしてテーブルに残る。"]}]),
    sec("性能・可用性", [{"ul": ["EnableRetryOnFailure は使わない(明示的なトランザクションと併用できないため)。プロバイダー設定は EcShopDbOptions.Configure に集約しアプリ・テスト・設計時ツールで共有。",
        "外部通信(決済)はトランザクションの外で行い、応答待ちの間に DB ロックを保持しない。", "決済要求のタイムアウトは TimeoutSeconds(既定 20 秒)。", "単一プロセス・単一 DB で冗長化は無い。"]}]),
]})
S.append({"title": "設定", "sections": [
    sec("appsettings.json", [{"table": {"head": ["キー", "既定値", "説明"], "widths": ["46mm", "60mm", ""], "rows": [
        ["ConnectionStrings:EcShop", "Server=(localdb)\\EcShop;Database=EcShopDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True;Encrypt=False", "接続文字列(Windows 認証)"],
        ["Logging:LogLevel", "Default=Information ほか", "ログレベル"], ["AllowedHosts", "*", "許可するホスト"], ["Payments:Transport", "inprocess", "inprocess(プロセス内)/ rest(HTTP)"],
        ["Payments:RestBaseUrl", "http://localhost:5280/sandbox-psp", "rest 接続時の接続先"], ["Payments:ApiKey", "(サンドボックス用の値。本書では伏せる)", "rest 接続時の API キー。実運用では利用者シークレットや環境変数"],
        ["Payments:WebhookSecret", "(サンドボックス用の値。本書では伏せる)", "Webhook 署名の共有シークレット"], ["Payments:TimeoutSeconds", "20", "決済要求のタイムアウト(秒)"], ["Payments:SlipExpiryDays", "7", "コンビニ払いの支払期限(日)"]]}},
        {"p": "appsettings.Development.json はログレベルのみ。launchSettings.json のプロファイル: EcShop(https 7280 / http 5280)、EcShop (HTTP only)(http 5280)。いずれも ASPNETCORE_ENVIRONMENT=Development。UserSecretsId は ecshop-local-dev。接続文字列は環境変数 ConnectionStrings__EcShop で上書きできる(本書の撮影で使用)。"}], False),
    sec("サイト設定(AppSettings テーブル)", [{"table": {"head": ["キー", "初期値", "説明"], "widths": ["40mm", "34mm", ""], "rows": [
        ["SiteName", "Claude Store", "ショップ名"], ["PointEarnRate", "0.01", "ポイント付与率"], ["SignupBonusPoints", "500", "登録ボーナス"], ["AutoApproveReview", "false", "レビュー自動公開"],
        ["ContactEmail", "support@example.local", "お問い合わせ窓口(表示用)"], ["PaymentCaptureMode", "OnShipment", "売上確定のタイミング"]]}},
        {"p": "SettingsService がリクエスト内でキャッシュして読み出す。管理画面のサイト設定(管理者のみ)で変更する。"}]),
]})
S.append({"title": "ビルド・配置・運用", "sections": [
    sec("スクリプト", [{"table": {"head": ["ファイル", "内容"], "widths": ["40mm", ""], "rows": [
        ["setup-database.cmd", "sqllocaldb で専用インスタンス EcShop を作成・起動し、sqlcmd があれば EcShopDb を作って db\\01_schema.sql を適用"],
        ["start.cmd", "dotnet の有無を確認、インスタンスを作成または起動、ブラウザーで http://localhost:5280/ を開き dotnet run(EcShop (HTTP only))"],
        ["reset-database.cmd", "確認(Y/N)の後、EcShopDb を SINGLE_USER にして DROP。次回起動で再作成"], ["run-tests.cmd", "インスタンスを起動して dotnet test(EcShopDb_Test を作り直す)"]]}}], False),
    sec("運用", [{"ul": ["バックアップ機能は無い。必要なら LocalDB の EcShopDb をバックアップする。", "接続先を SQL Server Express 等に移す場合は ConnectionStrings:EcShop を変更し、db/01_schema.sql でスキーマを作成できる。",
        "実運用で決済代行会社を差し替える場合は IPaymentGateway を実装して Program.cs で登録し、接続先・API キー・Webhook シークレットを設定、決済代行会社側に通知先 https://{ドメイン}/payments/webhook/{providerCode} を登録する(設計書 8.8)。"]}]),
]})
S.append({"title": "テスト", "sections": [
    sec("テストの構成", [{"p": "tests/EcShop.Tests(xUnit)に 128 件(Fact 76、Theory 11 の InlineData 52)。DB を使うテストは専用インスタンス上の EcShopDb_Test を毎回作り直し、DatabaseCollection(ICollectionFixture)で 1 つにまとめて並行実行の衝突を防ぐ。"},
        {"table": {"head": ["テストクラス", "件数", "DB", "主な観点"], "widths": ["42mm", "12mm", "10mm", ""], "rows": [
            ["PricingCalculatorTests", "20", "―", "税率混在の税額、端数切捨て、クーポンの按分・上限・最低金額、送料無料判定、手数料、ポイントの上下限、付与額"],
            ["OrderWorkflowTests", "22", "―", "許可・禁止の遷移、終端、出荷後キャンセル不可、在庫を戻す遷移、売上集計対象、表示名"], ["PasswordHasherTests", "9", "―", "照合、ソルトの変化、壊れたハッシュ、平文を含まない"],
            ["CartAndCheckoutTests", "18", "○", "投入と合算、在庫・上限、かご統合、注文確定、送料・手数料、ポイント、クーポン、期限切れ、在庫不足時の全体取消、キャンセル、他人の注文の遮断、在庫調整、採番"],
            ["AdminReportTests", "6", "○", "商品別・カテゴリ別・日別売上、ダッシュボード、CSV、キャンセル除外"], ["CardValidatorTests", "26", "―", "Luhn、ブランド判定、有効期限の境界、CVC 桁数"],
            ["WebhookSignatureTests", "7", "―", "署名の再現性、改ざん検知、シークレット違い、署名なし・形式違い"],
            ["PaymentFlowTests", "20", "○", "与信、カード番号非保存の走査、拒否時の取消とかご復元、3-D セキュア、売上確定、即時売上、取消、全額・一部返金、コンビニと入金通知、署名不正、再送、代引・振込、冪等キー"]]}},
        {"p": "件数はテストコードの [Fact]・[InlineData] を数えて README・設計書の記載(128 件)と一致することを確認した。本書作成時にテストは実行していない。"}], False),
]})
S.append({"title": "制約事項・既知の課題", "sections": [
    sec("制約事項", [{"ul": ["決済の接続先は同梱の疑似決済会社で、実際の資金は動かない。", "メール送信なし(注文確認・出荷通知・パスワードリセットは未実装)。", "配送業者連携なし、追跡番号は手入力。", "画像アップロードなし。",
        "返金は注文単位(明細単位の一部返金は無い。金額指定の一部返金は可)。", "ポイントの有効期限なし。", "日本語・日本円のみ。", "ログイン試行制限・二要素認証・CSP・HTTPS 強制は未実装。"]}], False),
    sec("本書作成時の確認事項", [{"ul": ["3-D セキュアの画面は注文確定が必要なため撮影していない。", "Home/Error(本番相当環境の例外画面)は開発環境では表示されないため撮影していない。",
        "Products.ImageUrl の XML コメントは「/images/products/xxx.svg 形式」とあるが、wwwroot に images フォルダーは無く、未設定時は /image/product/{id} の生成画像を使う。"]}], False),
]})
srcf = [("Program.cs", "DI 登録(DbContextFactory・決済・サービス)、認証 2 スキームとポリシー、起動時の DataSeeder、ミドルウェアとルート"),
    ("Controllers/HomeController.cs", "トップ・ガイド・お問い合わせ・エラー・状態コード"), ("Controllers/ProductsController.cs", "商品一覧・詳細・レビュー投稿"), ("Controllers/CartController.cs", "かご操作"),
    ("Controllers/CheckoutController.cs", "注文手続き・再計算・確認・確定・完了"), ("Controllers/AccountController.cs", "ログイン・登録・マイページ一式"), ("Controllers/ImageController.cs", "商品画像の SVG 生成"),
    ("Controllers/PaymentsController.cs", "3-D セキュア画面と Webhook 受信"), ("Controllers/SandboxPspController.cs", "疑似決済会社の REST API"), ("Areas/Admin/Controllers/AuthController.cs", "管理ログイン"),
    ("Areas/Admin/Controllers/DashboardController.cs", "ダッシュボード"), ("Areas/Admin/Controllers/OrdersController.cs", "受注一覧・詳細・状態変更・メモ・CSV"), ("Areas/Admin/Controllers/ProductsController.cs", "商品・在庫"),
    ("Areas/Admin/Controllers/PaymentsController.cs", "決済一覧・通知ログ・売上確定・取消・返金・入金通知送信"), ("Areas/Admin/Controllers/MasterControllers.cs", "カテゴリ・会員・クーポン・レビュー・お問い合わせ・レポート・設定"),
    ("Infrastructure/Auth.cs", "スキーム名・ポリシー名・クレーム"), ("Infrastructure/CartCookieAccessor.cs", "かご Cookie"), ("Infrastructure/LayoutDataFilter.cs", "サイト名・カテゴリツリー・かご件数の共通ビューデータ"),
    ("ViewModels/StoreViewModels.cs", "画面の入力・表示モデルと検証属性"), ("EcShop.Core/Pricing/PricingCalculator.cs", "金額計算"), ("EcShop.Core/Common/OrderWorkflow.cs", "状態遷移規則"),
    ("EcShop.Core/Common/PasswordHasher.cs", "PBKDF2"), ("EcShop.Core/Services/*.cs", "カタログ・かご・注文・会員・管理・設定・決済の業務処理"), ("EcShop.Core/Payments/*.cs", "決済連携(契約・設定・登録・2 つのゲートウェイ・疑似決済会社・カード検査・署名)"),
    ("EcShop.Core/Data/*.cs", "DbContext・プロバイダー設定・設計時ファクトリー・初期データ・マイグレーション"), ("EcShop.Core/Entities/*.cs, Enums/*.cs", "エンティティと区分値")]
S.append({"title": "ソースファイル一覧", "appendix": True, "sections": [sec("ファイルと役割", [{"table": {"head": ["ファイル(EcShop.Web 配下、Core は明記)", "役割"], "widths": ["78mm", ""], "rows": [list(x) for x in srcf]}}], False)]})
json.dump(ss, open(os.path.join(OUT, "システム仕様書.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("tables", len(tables), "cols", sum(len(v["cols"]) for v in tables.values()), "nodesc", [(t, c[0]) for t, v in tables.items() for c in v["cols"] if not c[4]][:60])
