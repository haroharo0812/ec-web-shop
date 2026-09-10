IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [AdminUsers] (
        [Id] int NOT NULL IDENTITY,
        [LoginId] nvarchar(60) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [Name] nvarchar(60) NOT NULL,
        [Role] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [LastLoginAt] datetime2 NULL,
        CONSTRAINT [PK_AdminUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [AppSettings] (
        [Key] nvarchar(60) NOT NULL,
        [Value] nvarchar(200) NOT NULL,
        [Description] nvarchar(200) NULL,
        CONSTRAINT [PK_AppSettings] PRIMARY KEY ([Key])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Categories] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(20) NOT NULL,
        [Name] nvarchar(60) NOT NULL,
        [ParentId] int NULL,
        [SortOrder] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Categories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Categories_Categories_ParentId] FOREIGN KEY ([ParentId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Coupons] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(30) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [DiscountType] int NOT NULL,
        [DiscountValue] decimal(18,2) NOT NULL,
        [MinOrderAmount] decimal(18,2) NOT NULL,
        [MaxDiscountAmount] decimal(18,2) NOT NULL,
        [ValidFrom] datetime2 NOT NULL,
        [ValidTo] datetime2 NOT NULL,
        [UsageLimit] int NOT NULL,
        [PerCustomerLimit] int NOT NULL,
        [UsedCount] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Coupons] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [Id] int NOT NULL IDENTITY,
        [Email] nvarchar(120) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [Name] nvarchar(60) NOT NULL,
        [NameKana] nvarchar(60) NULL,
        [Phone] nvarchar(20) NULL,
        [PostalCode] nvarchar(8) NULL,
        [Prefecture] nvarchar(10) NULL,
        [City] nvarchar(60) NULL,
        [Address1] nvarchar(100) NULL,
        [Address2] nvarchar(100) NULL,
        [PointBalance] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [LastLoginAt] datetime2 NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Inquiries] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NULL,
        [Name] nvarchar(60) NOT NULL,
        [Email] nvarchar(120) NOT NULL,
        [Subject] nvarchar(120) NOT NULL,
        [Body] nvarchar(2000) NOT NULL,
        [IsHandled] bit NOT NULL,
        [ReplyNote] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Inquiries] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [PaymentMethods] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(20) NOT NULL,
        [Name] nvarchar(40) NOT NULL,
        [Description] nvarchar(120) NULL,
        [Fee] decimal(18,2) NOT NULL,
        [SortOrder] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_PaymentMethods] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [ShippingMethods] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(20) NOT NULL,
        [Name] nvarchar(40) NOT NULL,
        [Description] nvarchar(120) NULL,
        [Fee] decimal(18,2) NOT NULL,
        [FreeShippingThreshold] decimal(18,2) NOT NULL,
        [LeadDays] int NOT NULL,
        [SortOrder] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_ShippingMethods] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Products] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(30) NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [ShortDescription] nvarchar(200) NULL,
        [Description] nvarchar(max) NULL,
        [CategoryId] int NOT NULL,
        [Maker] nvarchar(60) NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [ListPrice] decimal(18,2) NULL,
        [TaxRate] decimal(5,4) NOT NULL,
        [StockQty] int NOT NULL,
        [SafetyStockQty] int NOT NULL,
        [MaxOrderQty] int NOT NULL,
        [IsPublished] bit NOT NULL,
        [IsFeatured] bit NOT NULL,
        [ImageUrl] nvarchar(200) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Products] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Products_StockQty] CHECK ([StockQty] >= 0),
        CONSTRAINT [FK_Products_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [CouponRedemptions] (
        [Id] int NOT NULL IDENTITY,
        [CouponId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [OrderId] int NOT NULL,
        [DiscountAmount] decimal(18,2) NOT NULL,
        [RedeemedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CouponRedemptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CouponRedemptions_Coupons_CouponId] FOREIGN KEY ([CouponId]) REFERENCES [Coupons] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Carts] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NULL,
        [SessionKey] nvarchar(64) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Carts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Carts_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [CustomerAddresses] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [Label] nvarchar(30) NOT NULL,
        [RecipientName] nvarchar(60) NOT NULL,
        [Phone] nvarchar(20) NULL,
        [PostalCode] nvarchar(8) NOT NULL,
        [Prefecture] nvarchar(10) NOT NULL,
        [City] nvarchar(60) NOT NULL,
        [Address1] nvarchar(100) NOT NULL,
        [Address2] nvarchar(100) NULL,
        [IsDefault] bit NOT NULL,
        CONSTRAINT [PK_CustomerAddresses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerAddresses_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [PointTransactions] (
        [Id] bigint NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [Type] int NOT NULL,
        [Points] int NOT NULL,
        [BalanceAfter] int NOT NULL,
        [OrderId] int NULL,
        [Note] nvarchar(200) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PointTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PointTransactions_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Orders] (
        [Id] int NOT NULL IDENTITY,
        [OrderNo] nvarchar(20) NOT NULL,
        [CustomerId] int NOT NULL,
        [Status] int NOT NULL,
        [OrderedAt] datetime2 NOT NULL,
        [ShipToName] nvarchar(60) NOT NULL,
        [ShipToPhone] nvarchar(20) NULL,
        [ShipToPostalCode] nvarchar(8) NOT NULL,
        [ShipToPrefecture] nvarchar(10) NOT NULL,
        [ShipToCity] nvarchar(60) NOT NULL,
        [ShipToAddress1] nvarchar(100) NOT NULL,
        [ShipToAddress2] nvarchar(100) NULL,
        [ShippingMethodId] int NOT NULL,
        [ShippingMethodName] nvarchar(40) NOT NULL,
        [ShippingFee] decimal(18,2) NOT NULL,
        [PaymentMethodId] int NOT NULL,
        [PaymentMethodName] nvarchar(40) NOT NULL,
        [PaymentFee] decimal(18,2) NOT NULL,
        [DesiredDeliveryDate] datetime2 NULL,
        [SubtotalExcludingTax] decimal(18,2) NOT NULL,
        [CouponDiscount] decimal(18,2) NOT NULL,
        [CouponId] int NULL,
        [CouponCode] nvarchar(30) NULL,
        [Tax8] decimal(18,2) NOT NULL,
        [Tax10] decimal(18,2) NOT NULL,
        [PointsUsed] int NOT NULL,
        [GrandTotal] decimal(18,2) NOT NULL,
        [PointsEarned] int NOT NULL,
        [CustomerNote] nvarchar(500) NULL,
        [AdminNote] nvarchar(500) NULL,
        [PaidAt] datetime2 NULL,
        [ShippedAt] datetime2 NULL,
        [TrackingNo] nvarchar(40) NULL,
        [CompletedAt] datetime2 NULL,
        [CancelledAt] datetime2 NULL,
        [CancelReason] nvarchar(200) NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_PaymentMethods_PaymentMethodId] FOREIGN KEY ([PaymentMethodId]) REFERENCES [PaymentMethods] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_ShippingMethods_ShippingMethodId] FOREIGN KEY ([ShippingMethodId]) REFERENCES [ShippingMethods] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Favorites] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [ProductId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Favorites] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Favorites_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Favorites_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [Reviews] (
        [Id] int NOT NULL IDENTITY,
        [ProductId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [Rating] int NOT NULL,
        [Title] nvarchar(80) NOT NULL,
        [Body] nvarchar(1000) NOT NULL,
        [Status] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Reviews] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Reviews_Rating] CHECK ([Rating] BETWEEN 1 AND 5),
        CONSTRAINT [FK_Reviews_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Reviews_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [StockTransactions] (
        [Id] bigint NOT NULL IDENTITY,
        [ProductId] int NOT NULL,
        [Type] int NOT NULL,
        [Quantity] int NOT NULL,
        [BalanceAfter] int NOT NULL,
        [OrderId] int NULL,
        [Note] nvarchar(200) NULL,
        [CreatedBy] nvarchar(60) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_StockTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockTransactions_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [CartItems] (
        [Id] int NOT NULL IDENTITY,
        [CartId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Quantity] int NOT NULL,
        [AddedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CartItems] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CartItems_Quantity] CHECK ([Quantity] > 0),
        CONSTRAINT [FK_CartItems_Carts_CartId] FOREIGN KEY ([CartId]) REFERENCES [Carts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CartItems_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderItems] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [ProductId] int NOT NULL,
        [ProductCode] nvarchar(30) NOT NULL,
        [ProductName] nvarchar(120) NOT NULL,
        [ImageUrl] nvarchar(200) NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [TaxRate] decimal(5,4) NOT NULL,
        [Quantity] int NOT NULL,
        [LineAmountExcludingTax] decimal(18,2) NOT NULL,
        CONSTRAINT [PK_OrderItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OrderItems_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_OrderItems_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderStatusHistories] (
        [Id] bigint NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [FromStatus] int NULL,
        [ToStatus] int NOT NULL,
        [ChangedBy] nvarchar(60) NOT NULL,
        [Note] nvarchar(200) NULL,
        [ChangedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderStatusHistories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OrderStatusHistories_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AdminUsers_LoginId] ON [AdminUsers] ([LoginId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CartItems_CartId_ProductId] ON [CartItems] ([CartId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CartItems_ProductId] ON [CartItems] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Carts_CustomerId] ON [Carts] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Carts_SessionKey] ON [Carts] ([SessionKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Categories_Code] ON [Categories] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Categories_ParentId] ON [Categories] ([ParentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CouponRedemptions_CouponId_CustomerId] ON [CouponRedemptions] ([CouponId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CouponRedemptions_OrderId] ON [CouponRedemptions] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Coupons_Code] ON [Coupons] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CustomerAddresses_CustomerId] ON [CustomerAddresses] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Customers_Email] ON [Customers] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Favorites_CustomerId_ProductId] ON [Favorites] ([CustomerId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Favorites_ProductId] ON [Favorites] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Inquiries_IsHandled_CreatedAt] ON [Inquiries] ([IsHandled], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItems_OrderId] ON [OrderItems] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderItems_ProductId] ON [OrderItems] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_CustomerId_OrderedAt] ON [Orders] ([CustomerId], [OrderedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Orders_OrderNo] ON [Orders] ([OrderNo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_PaymentMethodId] ON [Orders] ([PaymentMethodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_ShippingMethodId] ON [Orders] ([ShippingMethodId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_Status_OrderedAt] ON [Orders] ([Status], [OrderedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderStatusHistories_OrderId] ON [OrderStatusHistories] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentMethods_Code] ON [PaymentMethods] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PointTransactions_CustomerId_CreatedAt] ON [PointTransactions] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Products_CategoryId_IsPublished] ON [Products] ([CategoryId], [IsPublished]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Products_Code] ON [Products] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Products_Name] ON [Products] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reviews_CustomerId] ON [Reviews] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reviews_ProductId_Status] ON [Reviews] ([ProductId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ShippingMethods_Code] ON [ShippingMethods] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockTransactions_ProductId_CreatedAt] ON [StockTransactions] ([ProductId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909080811_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260909080811_InitialCreate', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    ALTER TABLE [PaymentMethods] ADD [ProviderCode] nvarchar(30) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    ALTER TABLE [PaymentMethods] ADD [Type] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [Type] int NOT NULL,
        [ProviderCode] nvarchar(30) NULL,
        [ProviderPaymentId] nvarchar(80) NULL,
        [Status] int NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CapturedAmount] decimal(18,2) NOT NULL,
        [RefundedAmount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [IdempotencyKey] nvarchar(64) NULL,
        [CardBrand] nvarchar(20) NULL,
        [CardLast4] nvarchar(4) NULL,
        [ActionUrl] nvarchar(300) NULL,
        [ActionToken] nvarchar(64) NULL,
        [PaymentSlipNo] nvarchar(40) NULL,
        [PaymentSlipStore] nvarchar(40) NULL,
        [ExpiresAt] datetime2 NULL,
        [FailureCode] nvarchar(40) NULL,
        [FailureMessage] nvarchar(200) NULL,
        [AuthorizedAt] datetime2 NULL,
        [CapturedAt] datetime2 NULL,
        [RefundedAt] datetime2 NULL,
        [VoidedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Payments_Amount] CHECK ([Amount] >= 0 AND [CapturedAmount] >= 0 AND [RefundedAmount] >= 0),
        CONSTRAINT [FK_Payments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE TABLE [PaymentWebhookEvents] (
        [Id] bigint NOT NULL IDENTITY,
        [ProviderCode] nvarchar(30) NOT NULL,
        [EventId] nvarchar(80) NOT NULL,
        [EventType] nvarchar(60) NOT NULL,
        [PayloadJson] nvarchar(2000) NULL,
        [SignatureValid] bit NOT NULL,
        [Result] nvarchar(200) NULL,
        [Processed] bit NOT NULL,
        [PaymentId] int NULL,
        [ReceivedAt] datetime2 NOT NULL,
        [ProcessedAt] datetime2 NULL,
        CONSTRAINT [PK_PaymentWebhookEvents] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE TABLE [SandboxGatewayRecords] (
        [Id] bigint NOT NULL IDENTITY,
        [PaymentId] nvarchar(80) NOT NULL,
        [IdempotencyKey] nvarchar(64) NULL,
        [MerchantOrderNo] nvarchar(40) NULL,
        [Status] int NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [CapturedAmount] decimal(18,2) NOT NULL,
        [RefundedAmount] decimal(18,2) NOT NULL,
        [CardBrand] nvarchar(20) NULL,
        [CardLast4] nvarchar(4) NULL,
        [ThreeDSecureToken] nvarchar(64) NULL,
        [SlipNo] nvarchar(40) NULL,
        [ExpiresAt] datetime2 NULL,
        [LastResponseJson] nvarchar(2000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_SandboxGatewayRecords] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE TABLE [PaymentTransactions] (
        [Id] bigint NOT NULL IDENTITY,
        [PaymentId] int NOT NULL,
        [Type] int NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Succeeded] bit NOT NULL,
        [ProviderTransactionId] nvarchar(80) NULL,
        [ResultCode] nvarchar(40) NULL,
        [Message] nvarchar(200) NULL,
        [RequestJson] nvarchar(2000) NULL,
        [ResponseJson] nvarchar(2000) NULL,
        [CreatedBy] nvarchar(60) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PaymentTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentTransactions_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_Payments_ActionToken] ON [Payments] ([ActionToken]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payments_OrderId] ON [Payments] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_Payments_ProviderPaymentId] ON [Payments] ([ProviderPaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_Payments_Status_CreatedAt] ON [Payments] ([Status], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_PaymentTransactions_PaymentId_CreatedAt] ON [PaymentTransactions] ([PaymentId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentWebhookEvents_ProviderCode_EventId] ON [PaymentWebhookEvents] ([ProviderCode], [EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_PaymentWebhookEvents_ReceivedAt] ON [PaymentWebhookEvents] ([ReceivedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_SandboxGatewayRecords_IdempotencyKey] ON [SandboxGatewayRecords] ([IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_SandboxGatewayRecords_PaymentId] ON [SandboxGatewayRecords] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    CREATE INDEX [IX_SandboxGatewayRecords_ThreeDSecureToken] ON [SandboxGatewayRecords] ([ThreeDSecureToken]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909232917_AddPaymentIntegration'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260909232917_AddPaymentIntegration', N'10.0.12');
END;

COMMIT;
GO

