SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackagingJob ADD CleanupStatus varchar(20) NULL,
 CleanupAttempts int NOT NULL CONSTRAINT DF_DrmPackagingJob_CleanupAttempts DEFAULT(0),
 CleanupNextUtc datetimeoffset NULL,CleanupCompletedUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.DrmPackagingJob ADD CONSTRAINT CK_DrmPackagingJob_Cleanup CHECK
 (CleanupAttempts BETWEEN 0 AND 8 AND (CleanupStatus IS NULL OR
 (Status IN ('Failed','Cancelled') AND PackageId IS NULL AND CleanupStatus IN ('Pending','Cleaned','Attention'))));
CREATE INDEX IX_DrmPackagingJob_Cleanup ON dbo.DrmPackagingJob(CleanupStatus,CleanupNextUtc);
COMMIT;
