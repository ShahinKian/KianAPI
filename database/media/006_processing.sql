SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaAsset ADD ProcessingAttempts int NOT NULL CONSTRAINT DF_MediaAsset_ProcessingAttempts DEFAULT 0,
 ProcessingLeaseId uniqueidentifier NULL, ProcessingLeaseUntilUtc datetimeoffset NULL, ProcessingError nvarchar(100) NULL;
GO
CREATE INDEX IX_MediaAsset_Processing ON dbo.MediaAsset(Status,ProcessingLeaseUntilUtc);
COMMIT;
