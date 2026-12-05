SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD HlsKeyVersion varchar(32) NULL, HlsVariantId uniqueidentifier NULL,
 EmbeddedWatermarkRequired bit NOT NULL CONSTRAINT DF_PlaybackSession_EmbeddedWatermarkRequired DEFAULT 0;
GO
UPDATE dbo.PlaybackSession SET EndedUtc=SYSUTCDATETIME() WHERE EndedUtc IS NULL;
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_HlsProtection CHECK(
 (HlsKeyVersion IS NULL OR HlsVariantId IS NOT NULL) AND
 (EmbeddedWatermarkRequired=0 OR (WatermarkCode IS NOT NULL AND HlsVariantId IS NOT NULL)));
CREATE INDEX IX_PlaybackSession_HlsKeyVersion ON dbo.PlaybackSession(HlsKeyVersion,ExpiresUtc);
COMMIT;
