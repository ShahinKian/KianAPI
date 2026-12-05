SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmVerificationJob ADD RetryOfJobId uniqueidentifier NULL, RetryDepth int NOT NULL CONSTRAINT DF_DrmVerificationJob_RetryDepth DEFAULT 0;
GO
ALTER TABLE dbo.DrmVerificationJob DROP CONSTRAINT CK_DrmVerificationJob_Status;
GO
ALTER TABLE dbo.DrmVerificationJob ADD CONSTRAINT CK_DrmVerificationJob_Status CHECK(Status IN ('Queued','Processing','Completed','Failed','Cancelled'));
ALTER TABLE dbo.DrmVerificationJob ADD CONSTRAINT UQ_DrmVerificationJob_TenantId_Id UNIQUE(TenantId,Id);
ALTER TABLE dbo.DrmVerificationJob ADD CONSTRAINT FK_DrmVerificationJob_Retry FOREIGN KEY(TenantId,RetryOfJobId) REFERENCES dbo.DrmVerificationJob(TenantId,Id);
ALTER TABLE dbo.DrmVerificationJob ADD CONSTRAINT CK_DrmVerificationJob_RetryDepth CHECK((RetryOfJobId IS NULL AND RetryDepth=0) OR (RetryOfJobId IS NOT NULL AND RetryDepth BETWEEN 1 AND 3));
CREATE UNIQUE INDEX UX_DrmVerificationJob_Retry ON dbo.DrmVerificationJob(TenantId,RetryOfJobId) WHERE RetryOfJobId IS NOT NULL;
CREATE TABLE dbo.DrmVerificationAudit(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,JobId uniqueidentifier NOT NULL,
 Action varchar(20) NOT NULL,ActorId bigint NOT NULL,Attempt int NOT NULL,FailureCode varchar(40) NULL,CreatedUtc datetimeoffset NOT NULL,
 CONSTRAINT FK_DrmVerificationAudit_Job FOREIGN KEY(TenantId,JobId) REFERENCES dbo.DrmVerificationJob(TenantId,Id));
CREATE INDEX IX_DrmVerificationAudit_Job ON dbo.DrmVerificationAudit(TenantId,JobId,CreatedUtc);
COMMIT;
