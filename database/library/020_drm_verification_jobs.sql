SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.DrmVerificationJob(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,PackageId uniqueidentifier NOT NULL,
 RequestId uniqueidentifier NOT NULL,PackageVersion varbinary(8) NOT NULL,ActorId bigint NOT NULL,Status varchar(20) NOT NULL,
 FailureCode varchar(40) NULL,Attempts int NOT NULL,FetchedArtifacts int NOT NULL,TotalArtifacts int NOT NULL,
 LeaseId uniqueidentifier NULL,LeaseUntilUtc datetimeoffset NULL,NextAttemptUtc datetimeoffset NULL,
 CreatedUtc datetimeoffset NOT NULL,UpdatedUtc datetimeoffset NOT NULL,RowVersion rowversion NOT NULL,
 CONSTRAINT FK_DrmVerificationJob_Package FOREIGN KEY(TenantId,PackageId) REFERENCES dbo.DrmPackage(TenantId,Id),
 CONSTRAINT CK_DrmVerificationJob_Status CHECK(Status IN ('Queued','Processing','Completed','Failed')),
 CONSTRAINT CK_DrmVerificationJob_Progress CHECK(Attempts>=0 AND FetchedArtifacts>=0 AND TotalArtifacts>=FetchedArtifacts),
 CONSTRAINT CK_DrmVerificationJob_Lease CHECK((LeaseId IS NULL AND LeaseUntilUtc IS NULL) OR (LeaseId IS NOT NULL AND LeaseUntilUtc IS NOT NULL)));
CREATE UNIQUE INDEX UX_DrmVerificationJob_Request ON dbo.DrmVerificationJob(TenantId,RequestId);
CREATE UNIQUE INDEX UX_DrmVerificationJob_Active ON dbo.DrmVerificationJob(TenantId,PackageId) WHERE Status IN ('Queued','Processing');
CREATE INDEX IX_DrmVerificationJob_Due ON dbo.DrmVerificationJob(Status,NextAttemptUtc,LeaseUntilUtc);
COMMIT;
