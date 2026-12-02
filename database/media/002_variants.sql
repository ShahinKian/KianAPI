SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaAsset ADD CONSTRAINT AK_MediaAsset_Tenant_Id UNIQUE(TenantId, Id);
CREATE TABLE dbo.MediaVariant (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 Format nvarchar(20) NOT NULL, ObjectPrefix nvarchar(500) NOT NULL, ManifestName nvarchar(100) NOT NULL,
 Height int NULL, SizeBytes bigint NOT NULL CHECK(SizeBytes>0), CreatedUtc datetimeoffset NOT NULL,
 UNIQUE(TenantId,AssetId,Format), FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id));
COMMIT;
