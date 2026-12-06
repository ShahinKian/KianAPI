SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaMultipartUpload ADD RecoveryAttempts int NOT NULL CONSTRAINT DF_MediaMultipartUpload_RecoveryAttempts DEFAULT(0),NextRecoveryUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.MediaMultipartUpload ADD CONSTRAINT CK_MediaMultipartUpload_RecoveryAttempts CHECK(RecoveryAttempts BETWEEN 0 AND 8);
CREATE INDEX IX_MediaMultipartUpload_NextRecoveryUtc ON dbo.MediaMultipartUpload(NextRecoveryUtc);
COMMIT;
