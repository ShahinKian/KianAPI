SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveTranscodingLease ADD SnapshotCleanedUtc datetimeoffset NULL, SnapshotCleanupRetryUtc datetimeoffset NULL;
GO
CREATE INDEX IX_LiveTranscodingLease_SnapshotCleanup ON dbo.LiveTranscodingLease(SnapshotCleanupRetryUtc,EndedUtc)
WHERE SnapshotCleanedUtc IS NULL AND EndedUtc IS NOT NULL;
COMMIT;
