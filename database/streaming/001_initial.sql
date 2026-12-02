-- Run once on a dedicated, empty Streaming database. Review and back up first.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.[LiveChannel] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveChannel] PRIMARY KEY,
    [TenantId] uniqueidentifier NOT NULL,
    [CenterId] uniqueidentifier NOT NULL,
    [Title] nvarchar(200) NOT NULL,
    [Description] nvarchar(2000) NOT NULL,
    [MediaKind] nvarchar(20) NOT NULL,
    [TimeZoneId] nvarchar(100) NOT NULL,
    [PosterKey] nvarchar(500) NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [Enabled] bit NOT NULL,
    [AllowAds] bit NOT NULL,
    [DvrSeconds] int NOT NULL,
    [RecordingEnabled] bit NOT NULL,
    [CatchupEnabled] bit NOT NULL,
    [MaxConcurrentViewers] int NULL
);

CREATE TABLE dbo.[LiveSource] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveSource] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [Protocol] nvarchar(20) NOT NULL,
    [EndpointRef] nvarchar(500) NOT NULL,
    [SecretRef] nvarchar(200) NOT NULL,
    [Priority] int NOT NULL,
    [Enabled] bit NOT NULL
);

CREATE TABLE dbo.[LiveOutput] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveOutput] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [Protocol] nvarchar(20) NOT NULL,
    [PlaybackKey] nvarchar(500) NOT NULL,
    [Width] int NULL,
    [Height] int NULL,
    [BitrateKbps] int NULL,
    [Enabled] bit NOT NULL
);

CREATE TABLE dbo.[LiveSchedule] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveSchedule] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [Title] nvarchar(200) NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [EndUtc] datetimeoffset NOT NULL,
    [ContentId] uniqueidentifier NULL,
    [AllowAds] bit NOT NULL
);

CREATE TABLE dbo.[LiveHealth] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveHealth] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [SourceId] uniqueidentifier NOT NULL,
    [CheckedUtc] datetimeoffset NOT NULL,
    [Healthy] bit NOT NULL,
    [BitrateKbps] int NULL,
    [LatencyMilliseconds] int NULL,
    [DroppedFrames] bigint NULL
);

CREATE TABLE dbo.[LiveRecording] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveRecording] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [StartedUtc] datetimeoffset NOT NULL,
    [EndedUtc] datetimeoffset NULL,
    [MediaAssetId] uniqueidentifier NULL,
    [Status] nvarchar(20) NOT NULL,
    [StorageKey] nvarchar(500) NOT NULL
);

CREATE TABLE dbo.[LiveAdBreak] (
    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_LiveAdBreak] PRIMARY KEY,
    [ChannelId] uniqueidentifier NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [DurationSeconds] int NOT NULL,
    [CueId] nvarchar(100) NOT NULL,
    [Status] nvarchar(20) NOT NULL
);

CREATE INDEX [IX_LiveChannel_TenantId_CenterId] ON dbo.[LiveChannel] ([TenantId], [CenterId]);
CREATE INDEX [IX_LiveSchedule_ChannelId_StartUtc] ON dbo.[LiveSchedule] ([ChannelId], [StartUtc]);
CREATE UNIQUE INDEX [IX_LiveAdBreak_ChannelId_CueId] ON dbo.[LiveAdBreak] ([ChannelId], [CueId]);
CREATE INDEX [IX_LiveHealth_ChannelId_CheckedUtc] ON dbo.[LiveHealth] ([ChannelId], [CheckedUtc]);
ALTER TABLE dbo.[LiveSource] ADD CONSTRAINT [FK_LiveSource_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
ALTER TABLE dbo.[LiveOutput] ADD CONSTRAINT [FK_LiveOutput_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
ALTER TABLE dbo.[LiveSchedule] ADD CONSTRAINT [FK_LiveSchedule_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
ALTER TABLE dbo.[LiveHealth] ADD CONSTRAINT [FK_LiveHealth_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
ALTER TABLE dbo.[LiveHealth] ADD CONSTRAINT [FK_LiveHealth_SourceId] FOREIGN KEY ([SourceId]) REFERENCES dbo.[LiveSource] ([Id]);
ALTER TABLE dbo.[LiveRecording] ADD CONSTRAINT [FK_LiveRecording_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
ALTER TABLE dbo.[LiveAdBreak] ADD CONSTRAINT [FK_LiveAdBreak_ChannelId] FOREIGN KEY ([ChannelId]) REFERENCES dbo.[LiveChannel] ([Id]);
COMMIT TRANSACTION;
