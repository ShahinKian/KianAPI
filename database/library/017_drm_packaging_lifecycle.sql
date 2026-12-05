SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackagingJob ADD DeadlineUtc datetimeoffset NULL,
 RetryCount int NOT NULL CONSTRAINT DF_DrmPackagingJob_RetryCount DEFAULT(0), FailureCode varchar(40) NULL;
GO
UPDATE dbo.DrmPackagingJob SET DeadlineUtc=DATEADD(hour,24,CreatedUtc);
GO
ALTER TABLE dbo.DrmPackagingJob ALTER COLUMN DeadlineUtc datetimeoffset NOT NULL;
ALTER TABLE dbo.DrmPackagingJob DROP CONSTRAINT CK_DrmPackagingJob_Status;
ALTER TABLE dbo.DrmPackagingJob ADD CONSTRAINT CK_DrmPackagingJob_Status CHECK
 ((Status='Completed' AND PackageId IS NOT NULL) OR (Status IN ('Queued','Processing','Failed','Cancelled') AND PackageId IS NULL)),
 CONSTRAINT CK_DrmPackagingJob_RetryCount CHECK(RetryCount BETWEEN 0 AND 3),
 CONSTRAINT AK_DrmPackagingJob_Tenant_Id UNIQUE(TenantId,Id);
CREATE TABLE dbo.DrmPackagingAudit(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,JobId uniqueidentifier NOT NULL,
 Action varchar(30) NOT NULL,FailureCode varchar(40) NULL,ActorId bigint NULL,CreatedUtc datetimeoffset NOT NULL,
 CONSTRAINT FK_DrmPackagingAudit_Job FOREIGN KEY(TenantId,JobId) REFERENCES dbo.DrmPackagingJob(TenantId,Id));
CREATE INDEX IX_DrmPackagingAudit_Job ON dbo.DrmPackagingAudit(TenantId,JobId,CreatedUtc);
COMMIT;
