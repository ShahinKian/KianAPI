SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD AssetId uniqueidentifier NULL;
-- Existing sessions are deliberately not rebound to an arbitrary asset.
UPDATE dbo.PlaybackSession SET EndedUtc=SYSUTCDATETIME() WHERE EndedUtc IS NULL;
COMMIT;
