SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.DrmProtectionPolicy(
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, Required bit NOT NULL, Widevine bit NOT NULL,
 PlayReady bit NOT NULL,FairPlay bit NOT NULL,Revision uniqueidentifier NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL,UpdatedBy bigint NOT NULL,RowVersion rowversion NOT NULL,
 CONSTRAINT CK_DrmPolicy_System CHECK(Required=0 OR Widevine=1 OR PlayReady=1 OR FairPlay=1));
CREATE TABLE dbo.DrmPackage(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,
 AssetId uniqueidentifier NOT NULL,ProviderCode varchar(40) NOT NULL,ProviderPackageRef nvarchar(200) NOT NULL,
 Scheme varchar(10) NOT NULL CHECK(Scheme IN ('cenc','cbcs')),Widevine bit NOT NULL,PlayReady bit NOT NULL,FairPlay bit NOT NULL,
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Pending','Verified','Revoked')),CreatedUtc datetimeoffset NOT NULL,
 CreatedBy bigint NOT NULL,RowVersion rowversion NOT NULL,
 CONSTRAINT FK_DrmPackage_Content FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id),
 CONSTRAINT CK_DrmPackage_System CHECK((Widevine=1 OR PlayReady=1 OR FairPlay=1) AND (FairPlay=0 OR Scheme='cbcs')));
CREATE INDEX IX_DrmPackage_Asset ON dbo.DrmPackage(TenantId,AssetId,Status);
CREATE UNIQUE INDEX UX_DrmPackage_Provider ON dbo.DrmPackage(TenantId,ProviderCode,ProviderPackageRef);
CREATE TABLE dbo.DrmPolicyAudit(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Revision uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL,Required bit NOT NULL,CreatedUtc datetimeoffset NOT NULL);
CREATE INDEX IX_DrmPolicyAudit_Tenant ON dbo.DrmPolicyAudit(TenantId,CreatedUtc);
COMMIT;
