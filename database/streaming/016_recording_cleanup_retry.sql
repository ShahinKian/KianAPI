SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveRecording ADD CleanupRetryUtc datetimeoffset NULL;
GO
CREATE INDEX IX_LiveRecording_CleanupRetry ON dbo.LiveRecording(Status,CleanupRetryUtc,RetainUntilUtc);
COMMIT;
