SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.AudiencePackage(
 TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,Name nvarchar(200) NOT NULL,
 Enabled bit NOT NULL,UpdatedUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,Id),CHECK(ActorId>0 AND LEN(Name)>0));
CREATE TABLE dbo.AudiencePackageContent(
 TenantId uniqueidentifier NOT NULL,PackageId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,
 PRIMARY KEY(TenantId,PackageId,ContentId),
 FOREIGN KEY(TenantId,PackageId) REFERENCES dbo.AudiencePackage(TenantId,Id),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.ContentRights(TenantId,ContentId));
CREATE INDEX IX_AudiencePackageContent_Content ON dbo.AudiencePackageContent(TenantId,ContentId,PackageId);
CREATE TABLE dbo.AudiencePackageMembership(
 TenantId uniqueidentifier NOT NULL,PackageId uniqueidentifier NOT NULL,UserId bigint NOT NULL,
 StartsUtc datetimeoffset NOT NULL,EndsUtc datetimeoffset NOT NULL,Revoked bit NOT NULL,ActorId bigint NOT NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,PackageId,UserId),
 FOREIGN KEY(TenantId,PackageId) REFERENCES dbo.AudiencePackage(TenantId,Id),
 CHECK(UserId>0 AND ActorId>0 AND EndsUtc>StartsUtc));
CREATE INDEX IX_AudiencePackageMembership_User ON dbo.AudiencePackageMembership(TenantId,UserId,PackageId);
COMMIT;
