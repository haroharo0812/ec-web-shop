using EcShop.Core.Common;
using EcShop.Core.Entities;
using EcShop.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace EcShop.Core.Data;

/// <summary>
/// 動作検証用の初期データを投入する。既にデータがある場合は何もしないので、
/// アプリを何度起動しても内容は増えない。
/// </summary>
public static class DataSeeder
{
    /// <summary>データベースを作成（マイグレーション適用）し、初期データを投入する。</summary>
    public static async Task InitializeAsync(EcShopDbContext db, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);
        await SeedAsync(db, ct);
        await BackfillMissingPaymentsAsync(db, ct);
    }

    /// <summary>
    /// 決済連携を追加する前に作られた注文には決済レコードが無いため、
    /// 支払方法と注文状態から辻褄の合う決済レコードを補う。
    /// 既に決済レコードがある注文には手を入れない。
    /// </summary>
    public static async Task BackfillMissingPaymentsAsync(EcShopDbContext db, CancellationToken ct = default)
    {
        var orphans = await db.Orders
            .Where(o => o.Payment == null)
            .OrderBy(o => o.Id)
            .ToListAsync(ct);
        if (orphans.Count == 0) return;

        var methods = await db.PaymentMethods.AsNoTracking().ToDictionaryAsync(m => m.Id, ct);
        var rnd = new Random(20260910);

        foreach (var order in orphans)
        {
            if (!methods.TryGetValue(order.PaymentMethodId, out var method)) continue;
            order.Payment = BuildDemoPayment(order, method, rnd);
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>初期データを投入する。</summary>
    public static async Task SeedAsync(EcShopDbContext db, CancellationToken ct = default)
    {
        if (await db.Products.AnyAsync(ct)) return;

        await SeedSettingsAsync(db, ct);
        await SeedMethodsAsync(db, ct);
        await SeedAdminsAsync(db, ct);
        var categories = await SeedCategoriesAsync(db, ct);
        await SeedProductsAsync(db, categories, ct);
        await SeedCouponsAsync(db, ct);
        var customers = await SeedCustomersAsync(db, ct);
        await SeedDemoOrdersAsync(db, customers, ct);
        await SeedReviewsAsync(db, customers, ct);
    }

    /// <summary>
    /// 設定値を投入する。既にある項目は上書きしないため、
    /// マイグレーションで追加済みの設定と重複しても問題なく動く。
    /// </summary>
    private static async Task SeedSettingsAsync(EcShopDbContext db, CancellationToken ct)
    {
        var defaults = new (string Key, string Value, string Description)[]
        {
            (SettingsService_KeySiteName, "Claude Store", "サイト名（ヘッダーに表示）"),
            ("PointEarnRate", "0.01", "ポイント付与率（0.01 = 1％）"),
            ("SignupBonusPoints", "500", "新規会員登録時の付与ポイント"),
            ("AutoApproveReview", "false", "レビューを自動で公開するか"),
            ("ContactEmail", "support@example.local", "お問い合わせ窓口"),
            ("PaymentCaptureMode", "OnShipment", "カード決済の売上確定タイミング（OnShipment＝出荷時／Immediate＝注文時）"),
        };

        var existing = await db.AppSettings.Select(s => s.Key).ToListAsync(ct);

        foreach (var (key, value, description) in defaults)
        {
            if (existing.Contains(key)) continue;
            db.AppSettings.Add(new AppSetting { Key = key, Value = value, Description = description });
        }

        await db.SaveChangesAsync(ct);
    }

    private const string SettingsService_KeySiteName = "SiteName";

    private static async Task SeedMethodsAsync(EcShopDbContext db, CancellationToken ct)
    {
        if (!await db.ShippingMethods.AnyAsync(ct))
        {
            db.ShippingMethods.AddRange(
                new ShippingMethod { Code = "NORMAL", Name = "通常配送", Description = "ご注文から 2〜4 日でお届けします。", Fee = 660m, FreeShippingThreshold = 10000m, LeadDays = 3, SortOrder = 1 },
                new ShippingMethod { Code = "EXPRESS", Name = "お急ぎ便", Description = "翌日〜翌々日にお届けします。", Fee = 1100m, FreeShippingThreshold = 0m, LeadDays = 1, SortOrder = 2 },
                new ShippingMethod { Code = "COOL", Name = "クール便", Description = "冷蔵・冷凍商品向けの配送方法です。", Fee = 1320m, FreeShippingThreshold = 0m, LeadDays = 2, SortOrder = 3 });
        }

        if (!await db.PaymentMethods.AnyAsync(ct))
        {
            db.PaymentMethods.AddRange(
                new PaymentMethod
                {
                    Code = "CARD", Name = "クレジットカード",
                    Description = "ご注文時に与信を取得し、出荷時に売上を確定します。",
                    Fee = 0m, SortOrder = 1,
                    Type = PaymentType.CardOnline, ProviderCode = "sandboxpay",
                },
                new PaymentMethod
                {
                    Code = "BANK", Name = "銀行振込（前払い）",
                    Description = "ご入金確認後の発送となります。",
                    Fee = 0m, SortOrder = 2, Type = PaymentType.BankTransfer,
                },
                new PaymentMethod
                {
                    Code = "COD", Name = "代金引換",
                    Description = "商品お受け取り時に配送員へお支払いください。",
                    Fee = 330m, SortOrder = 3, Type = PaymentType.CashOnDelivery,
                },
                new PaymentMethod
                {
                    Code = "CVS", Name = "コンビニ払い",
                    Description = "払込票番号を発行します。お近くのコンビニでお支払いください。",
                    Fee = 220m, SortOrder = 4,
                    Type = PaymentType.ConvenienceStore, ProviderCode = "sandboxpay",
                });
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedAdminsAsync(EcShopDbContext db, CancellationToken ct)
    {
        if (await db.AdminUsers.AnyAsync(ct)) return;
        db.AdminUsers.AddRange(
            new AdminUser { LoginId = "admin", PasswordHash = PasswordHasher.Hash("Admin#12345"), Name = "システム管理者", Role = AdminRole.Administrator },
            new AdminUser { LoginId = "staff", PasswordHash = PasswordHasher.Hash("Staff#12345"), Name = "受注担当", Role = AdminRole.Staff });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<Dictionary<string, Category>> SeedCategoriesAsync(EcShopDbContext db, CancellationToken ct)
    {
        var existing = await db.Categories.ToDictionaryAsync(c => c.Code, ct);
        if (existing.Count > 0) return existing;

        var parents = new (string Code, string Name)[]
        {
            ("KADEN", "家電"),
            ("FOOD", "食品・飲料"),
            ("FASHION", "ファッション"),
            ("INTERIOR", "インテリア"),
            ("SPORTS", "スポーツ・アウトドア"),
        };

        var order = 1;
        var map = new Dictionary<string, Category>();
        foreach (var p in parents)
        {
            var c = new Category { Code = p.Code, Name = p.Name, SortOrder = order++ * 100 };
            db.Categories.Add(c);
            map[p.Code] = c;
        }
        await db.SaveChangesAsync(ct);

        var children = new (string Code, string Name, string Parent)[]
        {
            ("KADEN-KITCHEN", "キッチン家電", "KADEN"),
            ("KADEN-LIFE", "生活家電", "KADEN"),
            ("KADEN-AV", "AV・オーディオ", "KADEN"),
            ("FOOD-DRINK", "コーヒー・お茶", "FOOD"),
            ("FOOD-SWEETS", "お菓子", "FOOD"),
            ("FOOD-SEASON", "調味料・食材", "FOOD"),
            ("FASHION-MENS", "メンズ", "FASHION"),
            ("FASHION-LADIES", "レディース", "FASHION"),
            ("FASHION-BAG", "バッグ・小物", "FASHION"),
            ("INTERIOR-FURNITURE", "家具", "INTERIOR"),
            ("INTERIOR-LIGHT", "照明", "INTERIOR"),
            ("INTERIOR-STORAGE", "収納", "INTERIOR"),
            ("SPORTS-FITNESS", "フィットネス", "SPORTS"),
            ("SPORTS-OUTDOOR", "アウトドア", "SPORTS"),
        };

        var sub = 1;
        foreach (var c in children)
        {
            var entity = new Category
            {
                Code = c.Code,
                Name = c.Name,
                ParentId = map[c.Parent].Id,
                SortOrder = map[c.Parent].SortOrder + sub++,
            };
            db.Categories.Add(entity);
            map[c.Code] = entity;
        }
        await db.SaveChangesAsync(ct);
        return map;
    }

    private static async Task SeedProductsAsync(EcShopDbContext db, Dictionary<string, Category> categories, CancellationToken ct)
    {
        // (コード, 商品名, カテゴリ, メーカー, 税抜単価, 定価, 税率, 在庫, おすすめ, 概要)
        var rows = new (string Code, string Name, string Cat, string Maker, decimal Price, decimal? List, decimal Tax, int Stock, bool Featured, string Summary)[]
        {
            ("KIT-1001", "全自動コーヒーメーカー CM-800", "KADEN-KITCHEN", "Brewline", 24800m, 29800m, 0.10m, 24, true, "豆から挽いて淹れる全自動タイプ。保温ポット付きで 6 杯分まで一度に抽出できます。"),
            ("KIT-1002", "スチームオーブントースター OT-320", "KADEN-KITCHEN", "Brewline", 18500m, null, 0.10m, 31, true, "庫内にスチームを回して外はさくっと中はふんわり焼き上げます。"),
            ("KIT-1003", "電気ケトル 1.0L KT-100", "KADEN-KITCHEN", "Brewline", 5480m, 6800m, 0.10m, 62, false, "温度設定は 60〜100℃を 5℃刻みで指定できます。空焚き防止機構つき。"),
            ("KIT-1004", "ハンドブレンダー HB-450", "KADEN-KITCHEN", "Kitchenia", 9800m, null, 0.10m, 18, false, "つぶす・混ぜる・刻むを 1 台で。アタッチメント 4 種同梱。"),
            ("KIT-1005", "電子レンジ 18L MW-180", "KADEN-KITCHEN", "Kitchenia", 21800m, 25800m, 0.10m, 9, false, "ワンタッチのあたためキーとヘルツフリー電源に対応しています。"),
            ("KIT-1006", "圧力鍋 3.0L PC-300", "KADEN-KITCHEN", "Kitchenia", 12800m, null, 0.10m, 14, false, "2 段階の圧力切り替えで、煮込み料理を短時間で仕上げます。"),

            ("LIF-2001", "空気清浄機 25畳 AP-250", "KADEN-LIFE", "Airly", 39800m, 46800m, 0.10m, 12, true, "HEPA フィルター搭載。25 畳まで対応し、就寝時は静音運転に切り替わります。"),
            ("LIF-2002", "サイクロン掃除機 VC-700", "KADEN-LIFE", "Airly", 27800m, null, 0.10m, 21, false, "紙パック不要。標準モードで約 40 分の連続運転が可能です。"),
            ("LIF-2003", "衣類スチーマー GS-120", "KADEN-LIFE", "Airly", 8900m, 10800m, 0.10m, 45, false, "立ち上がり 25 秒。ハンガーに掛けたままシワを伸ばせます。"),
            ("LIF-2004", "サーキュレーター DC-15", "KADEN-LIFE", "Windo", 6800m, null, 0.10m, 53, false, "DC モーター採用で消費電力を抑えつつ、上下左右の自動首振りに対応。"),
            ("LIF-2005", "除湿機 コンプレッサー式 DH-90", "KADEN-LIFE", "Windo", 32800m, null, 0.10m, 7, false, "1 日あたり最大 9L の除湿能力。衣類乾燥モードを搭載しています。"),

            ("AV-3001", "ワイヤレスヘッドホン WH-900", "KADEN-AV", "Sonora", 34800m, 39800m, 0.10m, 27, true, "ノイズキャンセリング対応。連続再生は最大 32 時間です。"),
            ("AV-3002", "完全ワイヤレスイヤホン TW-210", "KADEN-AV", "Sonora", 15800m, null, 0.10m, 40, true, "小型軽量で装着感が軽く、マルチポイント接続に対応します。"),
            ("AV-3003", "ポータブルスピーカー PS-40", "KADEN-AV", "Sonora", 11800m, 13800m, 0.10m, 33, false, "IPX7 の防水性能。浴室やアウトドアでも使えます。"),
            ("AV-3004", "サウンドバー SB-500", "KADEN-AV", "Sonora", 42800m, null, 0.10m, 6, false, "テレビと HDMI 1 本で接続でき、3D サラウンドを再現します。"),

            ("FOD-4001", "スペシャルティコーヒー豆 200g（深煎り）", "FOOD-DRINK", "Roast Lab", 1580m, null, 0.08m, 120, true, "チョコレートのような甘みとコクのある深煎りブレンドです。"),
            ("FOD-4002", "スペシャルティコーヒー豆 200g（中煎り）", "FOOD-DRINK", "Roast Lab", 1580m, null, 0.08m, 118, false, "柑橘系の明るい酸味が特長のシングルオリジンです。"),
            ("FOD-4003", "有機ドリップバッグ 30袋セット", "FOOD-DRINK", "Roast Lab", 2980m, 3480m, 0.08m, 64, true, "有機 JAS 認証の豆を使用。個包装なので職場でも手軽に楽しめます。"),
            ("FOD-4004", "宇治抹茶 30g", "FOOD-DRINK", "Uji Green", 1980m, null, 0.08m, 40, false, "石臼挽きの一番茶。お点前にも料理にも使えます。"),
            ("FOD-4005", "和紅茶 ティーバッグ 20包", "FOOD-DRINK", "Uji Green", 1280m, null, 0.08m, 85, false, "国産茶葉を使用した、渋みの少ないやさしい味わいの紅茶です。"),
            ("FOD-4101", "焼き菓子詰め合わせ 12個入", "FOOD-SWEETS", "Petit Four", 3200m, null, 0.08m, 36, true, "フィナンシェとマドレーヌの詰め合わせ。手土産にも向く化粧箱入りです。"),
            ("FOD-4102", "ビターチョコレート 6枚セット", "FOOD-SWEETS", "Petit Four", 2400m, 2800m, 0.08m, 52, false, "カカオ分 70％。産地違いの 6 種を食べ比べできます。"),
            ("FOD-4201", "エキストラバージンオリーブオイル 500ml", "FOOD-SEASON", "Terra", 2680m, null, 0.08m, 44, false, "低温圧搾。フルーティーな香りでサラダにそのまま使えます。"),
            ("FOD-4202", "天然醸造しょうゆ 900ml", "FOOD-SEASON", "Terra", 980m, null, 0.08m, 90, false, "杉桶で 2 年かけて熟成させた、香り高い濃口しょうゆです。"),
            ("FOD-4203", "だしパック 30包", "FOOD-SEASON", "Terra", 1480m, null, 0.08m, 76, false, "かつお・昆布・いわしをブレンド。煮出すだけで本格的なだしがとれます。"),

            ("MEN-5001", "オックスフォードシャツ", "FASHION-MENS", "Nordfield", 7800m, 9800m, 0.10m, 38, false, "洗いをかけた柔らかな風合い。ボタンダウンで一枚でも羽織りでも使えます。"),
            ("MEN-5002", "メリノウールニット", "FASHION-MENS", "Nordfield", 12800m, null, 0.10m, 22, true, "チクチクしにくい 18.5μm のメリノウールを使用しています。"),
            ("MEN-5003", "ストレッチチノパンツ", "FASHION-MENS", "Nordfield", 8900m, null, 0.10m, 30, false, "伸縮性のある生地で動きやすく、しわになりにくい仕上げです。"),
            ("LAD-5101", "リネンブレンドワンピース", "FASHION-LADIES", "Lumiere", 13800m, 16800m, 0.10m, 19, true, "リネン混のさらりとした肌触り。ウエストのドロストで印象を変えられます。"),
            ("LAD-5102", "カシミヤ混カーディガン", "FASHION-LADIES", "Lumiere", 15800m, null, 0.10m, 16, false, "軽く暖かいカシミヤ混。オフィスでも羽織りやすい落ち着いた色味です。"),
            ("BAG-5201", "本革トートバッグ", "FASHION-BAG", "Kuraft", 24800m, 28000m, 0.10m, 11, true, "植物タンニンなめしの牛革。A4 サイズの書類がそのまま入ります。"),
            ("BAG-5202", "撥水ビジネスリュック", "FASHION-BAG", "Kuraft", 16800m, null, 0.10m, 26, false, "15.6 インチ PC 対応のクッションポケット付き。撥水加工生地を使用。"),
            ("BAG-5203", "レザーミニ財布", "FASHION-BAG", "Kuraft", 9800m, null, 0.10m, 34, false, "手のひらサイズながらカード 6 枚と札入れを備えています。"),

            ("FUR-6001", "オーク無垢材ダイニングテーブル 幅140cm", "INTERIOR-FURNITURE", "Woodnote", 89800m, 108000m, 0.10m, 4, true, "オーク無垢材のテーブル。4 人掛けにちょうどよい幅 140cm です。"),
            ("FUR-6002", "ファブリックソファ 2人掛け", "INTERIOR-FURNITURE", "Woodnote", 68000m, null, 0.10m, 5, false, "カバーは取り外して洗濯できます。脚を外してローソファにも。"),
            ("FUR-6003", "折りたたみワークデスク 幅100cm", "INTERIOR-FURNITURE", "Woodnote", 21800m, null, 0.10m, 13, false, "使わないときは折りたたんで収納できる在宅勤務向けのデスクです。"),
            ("LGT-6101", "ペンダントライト 真鍮", "INTERIOR-LIGHT", "Lumen", 18800m, null, 0.10m, 15, false, "経年変化を楽しめる真鍮製のシェード。E26 電球に対応します。"),
            ("LGT-6102", "調光調色 LED シーリングライト 8畳", "INTERIOR-LIGHT", "Lumen", 12800m, 15800m, 0.10m, 28, false, "リモコンで明るさ 10 段階・色味 5 段階を切り替えられます。"),
            ("STG-6201", "スチールシェルフ 5段", "INTERIOR-STORAGE", "Rack&Co", 15800m, null, 0.10m, 17, false, "棚板の高さを 25mm ピッチで調整可能。耐荷重は 1 段あたり 40kg です。"),
            ("STG-6202", "布製収納ボックス 3個セット", "INTERIOR-STORAGE", "Rack&Co", 4200m, null, 0.10m, 58, false, "折りたたみ可能。使わないときは薄く畳んでしまえます。"),

            ("FIT-7001", "可変式ダンベル 24kg 2個セット", "SPORTS-FITNESS", "Ironway", 42800m, 49800m, 0.10m, 8, true, "ダイヤル操作で 2.5〜24kg を無段階に切り替えられます。"),
            ("FIT-7002", "ヨガマット 6mm", "SPORTS-FITNESS", "Ironway", 4800m, null, 0.10m, 70, false, "グリップ力の高い TPE 素材。収納ストラップ付きです。"),
            ("FIT-7003", "トレーニングベンチ フラット/インクライン", "SPORTS-FITNESS", "Ironway", 18800m, null, 0.10m, 10, false, "背もたれは 6 段階に角度を調整でき、折りたたんで収納できます。"),
            ("OUT-7101", "ツーバーナー キャンプストーブ", "SPORTS-OUTDOOR", "Fieldcraft", 22800m, null, 0.10m, 12, false, "CB 缶 2 本で使用でき、風防を立てたまま収納できます。"),
            ("OUT-7102", "軽量ドームテント 2人用", "SPORTS-OUTDOOR", "Fieldcraft", 34800m, 39800m, 0.10m, 6, true, "総重量 2.4kg。前室付きで荷物を雨から守れます。"),
            ("OUT-7103", "ステンレス真空ボトル 750ml", "SPORTS-OUTDOOR", "Fieldcraft", 3980m, null, 0.10m, 88, false, "保温 12 時間・保冷 24 時間。パッキンは分解して洗えます。"),
            ("OUT-7104", "アウトドアチェア ローバック", "SPORTS-OUTDOOR", "Fieldcraft", 8800m, null, 0.10m, 0, false, "座面が低めで焚き火まわりに向くチェア。収納袋付きです。"),
        };

        var baseDate = DateTime.Now.AddDays(-120);
        var index = 0;
        foreach (var r in rows)
        {
            var created = baseDate.AddDays(index * 2.4);
            db.Products.Add(new Product
            {
                Code = r.Code,
                Name = r.Name,
                CategoryId = categories[r.Cat].Id,
                Maker = r.Maker,
                UnitPrice = r.Price,
                ListPrice = r.List,
                TaxRate = r.Tax,
                StockQty = r.Stock,
                SafetyStockQty = 5,
                MaxOrderQty = r.Price >= 50000m ? 3 : 10,
                IsPublished = true,
                IsFeatured = r.Featured,
                ShortDescription = r.Summary,
                Description = BuildDescription(r.Name, r.Maker, r.Summary),
                CreatedAt = created,
                UpdatedAt = created,
            });
            index++;
        }
        await db.SaveChangesAsync(ct);

        // 初期在庫を入庫履歴として記録する。
        var products = await db.Products.AsNoTracking().Select(p => new { p.Id, p.StockQty, p.CreatedAt }).ToListAsync(ct);
        foreach (var p in products.Where(p => p.StockQty > 0))
        {
            db.StockTransactions.Add(new StockTransaction
            {
                ProductId = p.Id,
                Type = StockTransactionType.Receive,
                Quantity = p.StockQty,
                BalanceAfter = p.StockQty,
                Note = "初期在庫",
                CreatedBy = "seed",
                CreatedAt = p.CreatedAt,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private static string BuildDescription(string name, string maker, string summary) =>
        $"""
        {summary}

        ■ 商品について
        {maker} の「{name}」です。動作検証用のサンプルデータとして登録されている商品のため、
        記載内容は実在の製品を示すものではありません。

        ■ 仕様
        ・保証期間：お買い上げから 1 年間
        ・付属品：取扱説明書、保証書
        ・お届け：ご注文確定後、通常 2〜4 日以内に発送します

        ■ ご注意
        ・掲載画像はイメージです。
        ・在庫状況によってはお届けまでお時間をいただく場合があります。
        """;

    private static async Task SeedCouponsAsync(EcShopDbContext db, CancellationToken ct)
    {
        if (await db.Coupons.AnyAsync(ct)) return;
        var today = DateTime.Today;
        db.Coupons.AddRange(
            new Coupon
            {
                Code = "WELCOME500", Name = "新規会員 500 円割引", DiscountType = DiscountType.FixedAmount,
                DiscountValue = 500m, MinOrderAmount = 3000m, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(90),
                UsageLimit = 0, PerCustomerLimit = 1,
            },
            new Coupon
            {
                Code = "SPRING10", Name = "春の 10％ OFF（上限 3,000 円）", DiscountType = DiscountType.Percentage,
                DiscountValue = 10m, MinOrderAmount = 10000m, MaxDiscountAmount = 3000m,
                ValidFrom = today.AddDays(-10), ValidTo = today.AddDays(30), UsageLimit = 200, PerCustomerLimit = 2,
            },
            new Coupon
            {
                Code = "EXPIRED1000", Name = "期限切れテスト用 1,000 円割引", DiscountType = DiscountType.FixedAmount,
                DiscountValue = 1000m, MinOrderAmount = 5000m, ValidFrom = today.AddDays(-60), ValidTo = today.AddDays(-1),
                UsageLimit = 0, PerCustomerLimit = 1,
            });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<List<Customer>> SeedCustomersAsync(EcShopDbContext db, CancellationToken ct)
    {
        var existing = await db.Customers.ToListAsync(ct);
        if (existing.Count > 0) return existing;

        var rows = new (string Email, string Name, string Kana, string Phone, string Zip, string Pref, string City, string Addr1, string? Addr2, int Points)[]
        {
            ("taro@example.com", "山田 太郎", "ヤマダ タロウ", "03-1234-5678", "1000005", "東京都", "千代田区", "丸の内1-1-1", "サンプルマンション101", 1200),
            ("hanako@example.com", "佐藤 花子", "サトウ ハナコ", "06-2345-6789", "5300001", "大阪府", "大阪市北区", "梅田2-2-2", null, 350),
            ("kenji@example.com", "鈴木 健二", "スズキ ケンジ", "052-345-6789", "4600008", "愛知県", "名古屋市中区", "栄3-3-3", "栄ビル 5F", 0),
        };

        var customers = new List<Customer>();
        foreach (var r in rows)
        {
            var c = new Customer
            {
                Email = r.Email,
                PasswordHash = PasswordHasher.Hash("Passw0rd!"),
                Name = r.Name,
                NameKana = r.Kana,
                Phone = r.Phone,
                PostalCode = r.Zip,
                Prefecture = r.Pref,
                City = r.City,
                Address1 = r.Addr1,
                Address2 = r.Addr2,
                PointBalance = r.Points,
                CreatedAt = DateTime.Now.AddDays(-90),
            };
            db.Customers.Add(c);
            customers.Add(c);
        }
        await db.SaveChangesAsync(ct);

        foreach (var c in customers)
        {
            db.CustomerAddresses.Add(new CustomerAddress
            {
                CustomerId = c.Id,
                Label = "自宅",
                RecipientName = c.Name,
                Phone = c.Phone,
                PostalCode = c.PostalCode!,
                Prefecture = c.Prefecture!,
                City = c.City!,
                Address1 = c.Address1!,
                Address2 = c.Address2,
                IsDefault = true,
            });
            if (c.PointBalance > 0)
            {
                db.PointTransactions.Add(new PointTransaction
                {
                    CustomerId = c.Id,
                    Type = PointTransactionType.Adjust,
                    Points = c.PointBalance,
                    BalanceAfter = c.PointBalance,
                    Note = "サンプルデータの初期ポイント",
                    CreatedAt = c.CreatedAt,
                });
            }
        }

        db.CustomerAddresses.Add(new CustomerAddress
        {
            CustomerId = customers[0].Id,
            Label = "勤務先",
            RecipientName = "山田 太郎",
            Phone = "03-9999-0000",
            PostalCode = "1006001",
            Prefecture = "東京都",
            City = "千代田区",
            Address1 = "霞が関3-2-5",
            Address2 = "霞が関ビル 20F",
            IsDefault = false,
        });

        await db.SaveChangesAsync(ct);
        return customers;
    }

    private static async Task SeedDemoOrdersAsync(EcShopDbContext db, List<Customer> customers, CancellationToken ct)
    {
        if (await db.Orders.AnyAsync(ct)) return;

        var products = await db.Products.AsNoTracking().OrderBy(p => p.Id).ToListAsync(ct);
        var shipping = await db.ShippingMethods.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync(ct);
        var payments = await db.PaymentMethods.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        var rnd = new Random(20260909);

        // 直近 60 日分の受注をばらつかせて作る（売上グラフとレポートの確認用）。
        var statuses = new[]
        {
            OrderStatus.Completed, OrderStatus.Completed, OrderStatus.Completed,
            OrderStatus.Shipped, OrderStatus.Preparing, OrderStatus.Paid, OrderStatus.Pending, OrderStatus.Cancelled,
        };

        var seq = new Dictionary<string, int>();
        for (var i = 0; i < 45; i++)
        {
            var customer = customers[rnd.Next(customers.Count)];
            var orderedAt = DateTime.Now.AddDays(-rnd.Next(0, 60)).Date
                .AddHours(rnd.Next(9, 22)).AddMinutes(rnd.Next(0, 60));
            var ship = shipping[rnd.Next(shipping.Count)];
            var pay = payments[rnd.Next(payments.Count)];
            var status = statuses[rnd.Next(statuses.Length)];

            var lineCount = rnd.Next(1, 4);
            var picked = new HashSet<int>();
            var items = new List<OrderItem>();
            for (var j = 0; j < lineCount; j++)
            {
                var p = products[rnd.Next(products.Count)];
                if (!picked.Add(p.Id)) continue;
                var qty = rnd.Next(1, 3);
                items.Add(new OrderItem
                {
                    ProductId = p.Id,
                    ProductCode = p.Code,
                    ProductName = p.Name,
                    ImageUrl = p.ImageUrl,
                    UnitPrice = p.UnitPrice,
                    TaxRate = p.TaxRate,
                    Quantity = qty,
                    LineAmountExcludingTax = p.UnitPrice * qty,
                });
            }
            if (items.Count == 0) continue;

            var pricing = Pricing.PricingCalculator.Calculate(new Pricing.PricingInput
            {
                Lines = items.Select(x => new Pricing.PricingLine(x.ProductId, x.UnitPrice, x.TaxRate, x.Quantity)).ToList(),
                Shipping = new Pricing.ShippingTerms(ship.Fee, ship.FreeShippingThreshold),
                PaymentFee = pay.Fee,
                PointEarnRate = 0.01m,
            });

            var key = orderedAt.ToString("yyyyMMdd");
            seq[key] = seq.TryGetValue(key, out var n) ? n + 1 : 1;

            var order = new Order
            {
                OrderNo = $"{key}-{seq[key]:D4}",
                CustomerId = customer.Id,
                Status = status,
                OrderedAt = orderedAt,
                ShipToName = customer.Name,
                ShipToPhone = customer.Phone,
                ShipToPostalCode = customer.PostalCode!,
                ShipToPrefecture = customer.Prefecture!,
                ShipToCity = customer.City!,
                ShipToAddress1 = customer.Address1!,
                ShipToAddress2 = customer.Address2,
                ShippingMethodId = ship.Id,
                ShippingMethodName = ship.Name,
                ShippingFee = pricing.ShippingFee,
                PaymentMethodId = pay.Id,
                PaymentMethodName = pay.Name,
                PaymentFee = pricing.PaymentFee,
                SubtotalExcludingTax = pricing.SubtotalExcludingTax,
                Tax8 = pricing.Tax8,
                Tax10 = pricing.Tax10,
                GrandTotal = pricing.GrandTotal,
                PointsEarned = pricing.PointsEarned,
                PaidAt = status is OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.Shipped or OrderStatus.Completed
                    ? orderedAt.AddHours(2) : null,
                ShippedAt = status is OrderStatus.Shipped or OrderStatus.Completed ? orderedAt.AddDays(1) : null,
                CompletedAt = status == OrderStatus.Completed ? orderedAt.AddDays(3) : null,
                CancelledAt = status == OrderStatus.Cancelled ? orderedAt.AddHours(5) : null,
                CancelReason = status == OrderStatus.Cancelled ? "お客様都合によるキャンセル" : null,
                TrackingNo = status is OrderStatus.Shipped or OrderStatus.Completed ? $"TRK{rnd.Next(100000, 999999)}" : null,
            };
            foreach (var it in items) order.Items.Add(it);
            order.Histories.Add(new OrderStatusHistory
            {
                ToStatus = OrderStatus.Pending, ChangedBy = customer.Email,
                Note = "注文を受け付けました。", ChangedAt = orderedAt,
            });
            if (order.PaidAt is { } paidAt)
                order.Histories.Add(new OrderStatusHistory
                {
                    FromStatus = OrderStatus.Pending, ToStatus = OrderStatus.Paid,
                    ChangedBy = "admin", ChangedAt = paidAt,
                });
            if (order.ShippedAt is { } shippedAt)
                order.Histories.Add(new OrderStatusHistory
                {
                    FromStatus = OrderStatus.Preparing, ToStatus = OrderStatus.Shipped,
                    ChangedBy = "admin", ChangedAt = shippedAt,
                });

            order.Payment = BuildDemoPayment(order, pay, rnd);

            db.Orders.Add(order);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>デモ用の注文に、支払方法と注文状態に合った決済レコードを作る。</summary>
    private static Payment BuildDemoPayment(Order order, PaymentMethod method, Random rnd)
    {
        var payment = new Payment
        {
            Type = method.Type,
            ProviderCode = method.IsOnline ? "sandboxpay" : null,
            Amount = order.GrandTotal,
            Currency = "JPY",
            CreatedAt = order.OrderedAt,
            UpdatedAt = order.OrderedAt,
        };

        if (method.Type == PaymentType.CardOnline)
        {
            var brands = new[] { "VISA", "Mastercard", "JCB" };
            payment.CardBrand = brands[rnd.Next(brands.Length)];
            payment.CardLast4 = rnd.Next(1000, 9999).ToString();
            payment.ProviderPaymentId = NewProviderId();
            payment.ExpiresAt = order.OrderedAt.AddDays(60);
        }
        else if (method.Type == PaymentType.ConvenienceStore)
        {
            payment.ProviderPaymentId = NewProviderId();
            payment.PaymentSlipNo = rnd.NextInt64(1_000_000_000_00, 9_999_999_999_99).ToString();
            payment.PaymentSlipStore = "サンドボックスマート";
            payment.ExpiresAt = order.OrderedAt.AddDays(7);
        }

        payment.Status = order.Status switch
        {
            OrderStatus.Pending => method.Type switch
            {
                PaymentType.CardOnline => PaymentStatus.Authorized,
                PaymentType.CashOnDelivery => PaymentStatus.NotRequired,
                _ => PaymentStatus.AwaitingPayment,
            },
            OrderStatus.Paid or OrderStatus.Preparing =>
                method.Type == PaymentType.CardOnline ? PaymentStatus.Authorized : PaymentStatus.Captured,
            OrderStatus.Shipped or OrderStatus.Completed => PaymentStatus.Captured,
            OrderStatus.Cancelled => PaymentStatus.Voided,
            OrderStatus.Refunded => PaymentStatus.Refunded,
            _ => PaymentStatus.Pending,
        };

        if (payment.Status is PaymentStatus.Authorized or PaymentStatus.Captured)
            payment.AuthorizedAt = order.OrderedAt.AddSeconds(3);

        if (payment.Status == PaymentStatus.Captured)
        {
            payment.CapturedAmount = payment.Amount;
            payment.CapturedAt = order.ShippedAt ?? order.PaidAt ?? order.OrderedAt.AddHours(2);
        }

        if (payment.Status == PaymentStatus.Refunded)
        {
            payment.CapturedAmount = payment.Amount;
            payment.CapturedAt = order.PaidAt ?? order.OrderedAt.AddHours(2);
            payment.RefundedAmount = payment.Amount;
            payment.RefundedAt = order.CancelledAt ?? order.OrderedAt.AddDays(2);
        }

        if (payment.Status == PaymentStatus.Voided)
            payment.VoidedAt = order.CancelledAt ?? order.OrderedAt.AddHours(5);

        // 決済代行会社とのやり取りの記録。管理画面の決済ログで内容を確認できるようにする。
        if (method.IsOnline)
        {
            payment.Transactions.Add(new PaymentTransaction
            {
                Type = method.Type == PaymentType.CardOnline
                    ? PaymentTransactionType.Authorize
                    : PaymentTransactionType.Issue,
                Amount = payment.Amount,
                Succeeded = true,
                ProviderTransactionId = NewProviderId(),
                ResultCode = method.Type == PaymentType.CardOnline ? "approved" : "slip_issued",
                Message = method.Type == PaymentType.CardOnline ? "与信を取得しました。" : "払込票を発行しました。",
                CreatedBy = "seed",
                CreatedAt = order.OrderedAt.AddSeconds(3),
            });

            if (payment.Status == PaymentStatus.Captured)
            {
                payment.Transactions.Add(new PaymentTransaction
                {
                    Type = PaymentTransactionType.Capture,
                    Amount = payment.Amount,
                    Succeeded = true,
                    ProviderTransactionId = NewProviderId(),
                    ResultCode = "captured",
                    Message = "売上を確定しました。",
                    CreatedBy = "seed",
                    CreatedAt = payment.CapturedAt ?? order.OrderedAt.AddHours(2),
                });
            }
        }

        return payment;
    }

    private static string NewProviderId() => $"pay_{Guid.NewGuid():N}"[..24];

    private static async Task SeedReviewsAsync(EcShopDbContext db, List<Customer> customers, CancellationToken ct)
    {
        if (await db.Reviews.AnyAsync(ct)) return;

        var codes = new (string Code, int Rating, string Title, string Body, int CustomerIndex, ReviewStatus Status)[]
        {
            ("KIT-1001", 5, "毎朝の楽しみになりました", "豆から挽けるので香りがまったく違います。手入れも思ったより簡単でした。", 0, ReviewStatus.Approved),
            ("KIT-1001", 4, "音は少し大きめ", "味は文句なしですが、早朝に使うと家族が起きてしまうくらいの音はします。", 1, ReviewStatus.Approved),
            ("AV-3001", 5, "通勤が静かになった", "ノイズキャンセリングがよく効きます。付け心地も軽くて長時間でも疲れません。", 0, ReviewStatus.Approved),
            ("AV-3002", 4, "取り回しが良い", "ケースが小さく持ち歩きやすいです。接続の切り替えもスムーズでした。", 2, ReviewStatus.Approved),
            ("FOD-4001", 5, "深煎り好きにおすすめ", "苦味の奥に甘みがあり、ミルクとの相性も良かったです。リピートします。", 1, ReviewStatus.Approved),
            ("FOD-4003", 4, "職場用に便利", "個包装なので職場で気軽に飲めます。お湯の量で濃さを調整できました。", 2, ReviewStatus.Approved),
            ("BAG-5201", 5, "作りが丁寧", "革の厚みがあり型崩れしません。使い込むほど色が深くなるのが楽しみです。", 1, ReviewStatus.Approved),
            ("FUR-6001", 4, "存在感があります", "天板の質感が良く部屋の印象が変わりました。組み立ては 2 人がかりでした。", 0, ReviewStatus.Approved),
            ("FIT-7001", 5, "場所を取らない", "重量の切り替えが速く、省スペースで助かっています。", 2, ReviewStatus.Approved),
            ("LIF-2001", 3, "サイズ感は要確認", "性能は満足ですが、思ったより大きいので設置場所は事前に測った方がよいです。", 0, ReviewStatus.Pending),
            ("OUT-7102", 4, "ソロなら十分", "設営が簡単で、前室に荷物を置けるのが便利でした。", 1, ReviewStatus.Pending),
        };

        var products = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.Code, ct);
        var day = 40;
        foreach (var r in codes)
        {
            if (!products.TryGetValue(r.Code, out var p)) continue;
            db.Reviews.Add(new Review
            {
                ProductId = p.Id,
                CustomerId = customers[r.CustomerIndex].Id,
                Rating = r.Rating,
                Title = r.Title,
                Body = r.Body,
                Status = r.Status,
                CreatedAt = DateTime.Now.AddDays(-day--),
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
