SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantStoragePlacement (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, LocationCode nvarchar(40) NOT NULL,
 RowVersion rowversion NOT NULL, FOREIGN KEY(LocationCode) REFERENCES dbo.MediaStorageLocation(Code));
CREATE INDEX IX_MediaAsset_Location ON dbo.MediaAsset(StorageLocationCode);
CREATE INDEX IX_MediaVariant_Location ON dbo.MediaVariant(StorageLocationCode);
COMMIT;
