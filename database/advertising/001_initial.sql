-- Run once on a dedicated, empty Advertising database. Review and back up first.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.[AdvertisingPolicy] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdvertisingPolicy] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NOT NULL,
    [Mode] nvarchar(30) NOT NULL,
    [PlatformShare] int NOT NULL,
    [PreRoll] bit NOT NULL,
    [MidRollSeconds] int NOT NULL,
    [PostRoll] bit NOT NULL,
    [MinContentSeconds] int NOT NULL,
    [MaxAdsPerBreak] int NOT NULL,
    [MaxAdSeconds] int NOT NULL,
    [FrequencyCap] int NOT NULL,
    [Enabled] bit NOT NULL
);

CREATE TABLE dbo.[Advertiser] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_Advertiser] PRIMARY KEY,
    [OwnerTenantId] uniqueidentifier NULL,
    [Name] nvarchar(200) NOT NULL,
    [Industry] nvarchar(100) NOT NULL,
    [Active] bit NOT NULL
);

CREATE TABLE dbo.[AdCategory] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdCategory] PRIMARY KEY,
    [ParentId] uniqueidentifier NULL,
    [Name] nvarchar(150) NOT NULL,
    [Active] bit NOT NULL
);

CREATE TABLE dbo.[AdCampaign] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdCampaign] PRIMARY KEY,
    [OwnerTenantId] uniqueidentifier NULL,
    [AdvertiserId] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [EndUtc] datetimeoffset NOT NULL,
    [Priority] int NOT NULL,
    [Weight] int NOT NULL,
    [Approved] bit NOT NULL,
    [Active] bit NOT NULL,
    [MaxImpressions] bigint NULL,
    [Budget] decimal(19,4) NULL,
    [Currency] nvarchar(3) NOT NULL,
    [PricingModel] nvarchar(20) NOT NULL,
    [UnitPrice] decimal(19,4) NOT NULL
);

CREATE TABLE dbo.[AdCreative] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdCreative] PRIMARY KEY,
    [CampaignId] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [MediaKey] nvarchar(500) NOT NULL,
    [MediaKind] nvarchar(20) NOT NULL,
    [DurationSeconds] int NOT NULL,
    [Approved] bit NOT NULL,
    [Active] bit NOT NULL
);

CREATE TABLE dbo.[AdTarget] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdTarget] PRIMARY KEY,
    [CampaignId] uniqueidentifier NOT NULL,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NULL,
    [CategoryId] uniqueidentifier NULL,
    [Placement] nvarchar(20) NOT NULL,
    [Excluded] bit NOT NULL
);

CREATE TABLE dbo.[ContextCategory] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_ContextCategory] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NOT NULL,
    [ContentId] uniqueidentifier NULL,
    [CategoryId] uniqueidentifier NOT NULL
);

CREATE TABLE dbo.[AdExclusivity] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdExclusivity] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NULL,
    [CategoryId] uniqueidentifier NULL,
    [Placement] nvarchar(20) NOT NULL,
    [AdvertiserId] uniqueidentifier NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [EndUtc] datetimeoffset NOT NULL
);

CREATE TABLE dbo.[AdContract] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdContract] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [AdvertiserId] uniqueidentifier NOT NULL,
    [CampaignId] uniqueidentifier NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [EndUtc] datetimeoffset NOT NULL,
    [PlatformRevenuePercent] decimal(19,4) NOT NULL,
    [ContractValue] decimal(19,4) NOT NULL,
    [Currency] nvarchar(3) NOT NULL,
    [Status] nvarchar(20) NOT NULL
);

CREATE TABLE dbo.[AdDelivery] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdDelivery] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NOT NULL,
    [CampaignId] uniqueidentifier NOT NULL,
    [CreativeId] uniqueidentifier NOT NULL,
    [UserId] bigint NOT NULL,
    [SessionId] uniqueidentifier NOT NULL,
    [BreakKey] nvarchar(100) NOT NULL,
    [Placement] nvarchar(20) NOT NULL,
    [CreatedUtc] datetimeoffset NOT NULL,
    [ExpiresUtc] datetimeoffset NOT NULL
);

CREATE TABLE dbo.[AdPlaybackEvent] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdPlaybackEvent] PRIMARY KEY,
    [DeliveryId] uniqueidentifier NOT NULL,
    [EventType] nvarchar(20) NOT NULL,
    [CreatedUtc] datetimeoffset NOT NULL,
    [PositionSeconds] int NOT NULL
);

CREATE TABLE dbo.[AdProductionOrder] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_AdProductionOrder] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [AdvertiserId] uniqueidentifier NOT NULL,
    [Brief] nvarchar(4000) NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [CreatedUtc] datetimeoffset NOT NULL
);

CREATE UNIQUE INDEX [IX_AdvertisingPolicy_TenantId_CenterId] ON dbo.[AdvertisingPolicy] ([TenantId], [CenterId]);
CREATE UNIQUE INDEX [IX_ContextCategory_TenantId_CenterId_ContentId_CategoryId] ON dbo.[ContextCategory] ([TenantId], [CenterId], [ContentId], [CategoryId]);
CREATE UNIQUE INDEX [IX_AdDelivery_TenantId_UserId_SessionId_BreakKey] ON dbo.[AdDelivery] ([TenantId], [UserId], [SessionId], [BreakKey]);
CREATE INDEX [IX_AdDelivery_CampaignId_CreatedUtc] ON dbo.[AdDelivery] ([CampaignId], [CreatedUtc]);
CREATE UNIQUE INDEX [IX_AdPlaybackEvent_DeliveryId_EventType] ON dbo.[AdPlaybackEvent] ([DeliveryId], [EventType]);
CREATE INDEX [IX_AdTarget_TenantId_CenterId_CategoryId] ON dbo.[AdTarget] ([TenantId], [CenterId], [CategoryId]);
CREATE INDEX [IX_AdExclusivity_TenantId_StartUtc_EndUtc] ON dbo.[AdExclusivity] ([TenantId], [StartUtc], [EndUtc]);
ALTER TABLE dbo.[AdCategory] ADD CONSTRAINT [FK_AdCategory_ParentId] FOREIGN KEY ([ParentId]) REFERENCES dbo.[AdCategory] ([Id]);
ALTER TABLE dbo.[AdCampaign] ADD CONSTRAINT [FK_AdCampaign_AdvertiserId] FOREIGN KEY ([AdvertiserId]) REFERENCES dbo.[Advertiser] ([Id]);
ALTER TABLE dbo.[AdCreative] ADD CONSTRAINT [FK_AdCreative_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES dbo.[AdCampaign] ([Id]);
ALTER TABLE dbo.[AdTarget] ADD CONSTRAINT [FK_AdTarget_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES dbo.[AdCampaign] ([Id]);
ALTER TABLE dbo.[AdTarget] ADD CONSTRAINT [FK_AdTarget_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.[AdCategory] ([Id]);
ALTER TABLE dbo.[ContextCategory] ADD CONSTRAINT [FK_ContextCategory_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.[AdCategory] ([Id]);
ALTER TABLE dbo.[AdExclusivity] ADD CONSTRAINT [FK_AdExclusivity_AdvertiserId] FOREIGN KEY ([AdvertiserId]) REFERENCES dbo.[Advertiser] ([Id]);
ALTER TABLE dbo.[AdExclusivity] ADD CONSTRAINT [FK_AdExclusivity_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.[AdCategory] ([Id]);
ALTER TABLE dbo.[AdContract] ADD CONSTRAINT [FK_AdContract_AdvertiserId] FOREIGN KEY ([AdvertiserId]) REFERENCES dbo.[Advertiser] ([Id]);
ALTER TABLE dbo.[AdContract] ADD CONSTRAINT [FK_AdContract_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES dbo.[AdCampaign] ([Id]);
ALTER TABLE dbo.[AdDelivery] ADD CONSTRAINT [FK_AdDelivery_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES dbo.[AdCampaign] ([Id]);
ALTER TABLE dbo.[AdDelivery] ADD CONSTRAINT [FK_AdDelivery_CreativeId] FOREIGN KEY ([CreativeId]) REFERENCES dbo.[AdCreative] ([Id]);
ALTER TABLE dbo.[AdPlaybackEvent] ADD CONSTRAINT [FK_AdPlaybackEvent_DeliveryId] FOREIGN KEY ([DeliveryId]) REFERENCES dbo.[AdDelivery] ([Id]);
ALTER TABLE dbo.[AdProductionOrder] ADD CONSTRAINT [FK_AdProductionOrder_AdvertiserId] FOREIGN KEY ([AdvertiserId]) REFERENCES dbo.[Advertiser] ([Id]);
COMMIT TRANSACTION;
