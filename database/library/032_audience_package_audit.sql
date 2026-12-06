SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.AudiencePackageAudit(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,PackageId uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL,UserId bigint NULL,Action varchar(20) NOT NULL,
 BeforeJson nvarchar(max) NULL,AfterJson nvarchar(max) NOT NULL,CreatedUtc datetimeoffset NOT NULL,
 FOREIGN KEY(TenantId,PackageId) REFERENCES dbo.AudiencePackage(TenantId,Id),
 CHECK(ActorId>0 AND (UserId IS NULL OR UserId>0)),
 CHECK(Action COLLATE Latin1_General_100_BIN2 IN ('Create','Update','Assign','Renew','Revoke')),
 CHECK((BeforeJson IS NULL OR (ISJSON(BeforeJson)=1 AND DATALENGTH(BeforeJson)<=32768)) AND ISJSON(AfterJson)=1 AND DATALENGTH(AfterJson)<=32768));
CREATE INDEX IX_AudiencePackageAudit_Package ON dbo.AudiencePackageAudit(TenantId,PackageId,CreatedUtc,Id);
COMMIT;
