SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT AK_PlaybackSession_Tenant_Id UNIQUE(TenantId,Id);
CREATE TABLE dbo.PlaybackQualityEvent(
 TenantId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,EventId uniqueidentifier NOT NULL,
 Kind varchar(20) NOT NULL,DurationMilliseconds int NULL,BitrateKbps int NULL,Height int NULL,ErrorCode varchar(20) NULL,
 ReceivedUtc datetimeoffset NOT NULL,
 PRIMARY KEY(TenantId,SessionId,EventId),
 FOREIGN KEY(TenantId,SessionId) REFERENCES dbo.PlaybackSession(TenantId,Id),
 CHECK(
 (Kind COLLATE Latin1_General_100_BIN2 IN ('Startup','Buffering') AND DurationMilliseconds IS NOT NULL AND DurationMilliseconds BETWEEN 1 AND 120000 AND BitrateKbps IS NULL AND Height IS NULL AND ErrorCode IS NULL)
 OR (Kind COLLATE Latin1_General_100_BIN2='Quality' AND DurationMilliseconds IS NULL AND BitrateKbps IS NOT NULL AND BitrateKbps BETWEEN 8 AND 100000 AND (Height IS NULL OR Height BETWEEN 144 AND 4320) AND ErrorCode IS NULL)
 OR (Kind COLLATE Latin1_General_100_BIN2='Error' AND DurationMilliseconds IS NULL AND BitrateKbps IS NULL AND Height IS NULL AND ErrorCode IS NOT NULL AND ErrorCode COLLATE Latin1_General_100_BIN2 IN ('Network','Decode','Manifest','License','Timeout','Unknown'))));
CREATE INDEX IX_PlaybackQualityEvent_Received ON dbo.PlaybackQualityEvent(TenantId,ReceivedUtc);
COMMIT;
