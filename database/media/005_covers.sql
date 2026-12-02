SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaCover (
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 RowVersion rowversion NOT NULL, PRIMARY KEY(TenantId,ContentId),
 FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id));
COMMIT;
