SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackagingJob ADD LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 NextAttemptUtc datetimeoffset NULL, ConsecutiveFailures int NOT NULL CONSTRAINT DF_DrmPackagingJob_Failures DEFAULT(0);
GO
ALTER TABLE dbo.DrmPackagingJob ADD CONSTRAINT CK_DrmPackagingJob_Lease CHECK
 ((LeaseId IS NULL AND LeaseUntilUtc IS NULL) OR (LeaseId IS NOT NULL AND LeaseUntilUtc IS NOT NULL)),
 CONSTRAINT CK_DrmPackagingJob_Failures CHECK(ConsecutiveFailures>=0);
CREATE INDEX IX_DrmPackagingJob_Due ON dbo.DrmPackagingJob(Status,NextAttemptUtc,LeaseUntilUtc);
COMMIT;
