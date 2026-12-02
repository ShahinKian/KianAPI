SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.BroadcastPlan (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, ChannelId uniqueidentifier NOT NULL,
 BroadcastDate date NOT NULL, TimeZoneId nvarchar(100) NOT NULL, StartUtc datetimeoffset NOT NULL, EndUtc datetimeoffset NOT NULL,
 Revision int NOT NULL CHECK(Revision>0), Status nvarchar(20) NOT NULL CHECK(Status IN ('Draft','Approved','Published','Superseded')),
 CreatedBy bigint NOT NULL, CreatedUtc datetimeoffset NOT NULL, ApprovedBy bigint NULL, ApprovedUtc datetimeoffset NULL,
 RowVersion rowversion NOT NULL, CHECK(EndUtc>StartUtc), FOREIGN KEY(ChannelId) REFERENCES dbo.LiveChannel(Id),
 UNIQUE(TenantId,ChannelId,BroadcastDate,Revision));
CREATE UNIQUE INDEX UX_BroadcastPlan_Published ON dbo.BroadcastPlan(TenantId,ChannelId,BroadcastDate) WHERE Status='Published';
CREATE TABLE dbo.BroadcastSlot (
 Id uniqueidentifier NOT NULL PRIMARY KEY, PlanId uniqueidentifier NOT NULL, Title nvarchar(300) NOT NULL,
 Kind nvarchar(20) NOT NULL CHECK(Kind IN ('Recorded','Live','Advertisement','Music','Jingle','Filler','AdBreak')),
 StartUtc datetimeoffset NOT NULL, EndUtc datetimeoffset NOT NULL, AssetId uniqueidentifier NULL, SourceId uniqueidentifier NULL,
 CreativeId uniqueidentifier NULL, FallbackAssetId uniqueidentifier NULL, InPointMilliseconds bigint NOT NULL CHECK(InPointMilliseconds>=0),
 TimingMode nvarchar(20) NOT NULL CHECK(TimingMode='Fixed'), IsRepeat bit NOT NULL, AllowAds bit NOT NULL,
 CHECK(EndUtc>StartUtc), UNIQUE(PlanId,Id), UNIQUE(PlanId,StartUtc), FOREIGN KEY(PlanId) REFERENCES dbo.BroadcastPlan(Id),
 CHECK((Kind IN ('Recorded','Music','Jingle','Filler') AND AssetId IS NOT NULL AND SourceId IS NULL AND CreativeId IS NULL)
 OR (Kind='Live' AND AssetId IS NULL AND SourceId IS NOT NULL AND CreativeId IS NULL AND FallbackAssetId IS NOT NULL)
 OR (Kind='Advertisement' AND AssetId IS NULL AND SourceId IS NULL AND CreativeId IS NOT NULL)
 OR (Kind='AdBreak' AND AssetId IS NULL AND SourceId IS NULL AND CreativeId IS NULL AND FallbackAssetId IS NOT NULL)));
CREATE TABLE dbo.BroadcastExecution (
 Id uniqueidentifier NOT NULL PRIMARY KEY, PlanId uniqueidentifier NOT NULL, SlotId uniqueidentifier NOT NULL,
 EventId uniqueidentifier NOT NULL UNIQUE, EventType nvarchar(20) NOT NULL, RecordedUtc datetimeoffset NOT NULL,
 ActualUtc datetimeoffset NOT NULL, Detail nvarchar(1000) NOT NULL, RecordedBy bigint NOT NULL,
 FOREIGN KEY(PlanId,SlotId) REFERENCES dbo.BroadcastSlot(PlanId,Id));
CREATE INDEX IX_BroadcastExecution_Plan ON dbo.BroadcastExecution(PlanId,RecordedUtc);
COMMIT;
