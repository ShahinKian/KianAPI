SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PlaybackWatermarkPolicy (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, Enabled bit NOT NULL DEFAULT 0,
 OpacityPercent int NOT NULL CHECK(OpacityPercent BETWEEN 15 AND 70),
 MoveIntervalSeconds int NOT NULL CHECK(MoveIntervalSeconds BETWEEN 10 AND 60),
 Revision uniqueidentifier NOT NULL, RowVersion rowversion NOT NULL);
ALTER TABLE dbo.PlaybackSession ADD WatermarkCode varchar(32) NULL, WatermarkPolicyRevision uniqueidentifier NULL,
 WatermarkOpacityPercent int NULL, WatermarkMoveIntervalSeconds int NULL;
GO
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_Watermark CHECK(
 (WatermarkCode IS NULL AND WatermarkPolicyRevision IS NULL AND WatermarkOpacityPercent IS NULL AND WatermarkMoveIntervalSeconds IS NULL) OR
 (WatermarkCode IS NOT NULL AND LEN(WatermarkCode)=32 AND WatermarkPolicyRevision IS NOT NULL AND WatermarkOpacityPercent IS NOT NULL AND WatermarkMoveIntervalSeconds IS NOT NULL AND WatermarkOpacityPercent BETWEEN 15 AND 70 AND WatermarkMoveIntervalSeconds BETWEEN 10 AND 60));
CREATE UNIQUE INDEX UX_PlaybackSession_Watermark ON dbo.PlaybackSession(TenantId,WatermarkCode) WHERE WatermarkCode IS NOT NULL;
CREATE TABLE dbo.PlaybackWatermarkAudit (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, SessionId uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL, CreatedUtc datetimeoffset NOT NULL);
CREATE INDEX IX_PlaybackWatermarkAudit_Session ON dbo.PlaybackWatermarkAudit(TenantId,SessionId,CreatedUtc);
COMMIT;
