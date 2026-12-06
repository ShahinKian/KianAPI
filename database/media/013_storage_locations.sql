SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaStorageLocation (
 Code nvarchar(40) NOT NULL PRIMARY KEY, Name nvarchar(100) NOT NULL, Enabled bit NOT NULL,
 CapacityBytes bigint NOT NULL CHECK(CapacityBytes>=0), RowVersion rowversion NOT NULL);
INSERT dbo.MediaStorageLocation(Code,Name,Enabled,CapacityBytes) VALUES('primary','Primary storage',1,0);
ALTER TABLE dbo.MediaAsset ADD StorageLocationCode nvarchar(40) NOT NULL CONSTRAINT DF_MediaAsset_StorageLocation DEFAULT 'primary';
GO
ALTER TABLE dbo.MediaVariant ADD StorageLocationCode nvarchar(40) NOT NULL CONSTRAINT DF_MediaVariant_StorageLocation DEFAULT 'primary';
GO
ALTER TABLE dbo.MediaAsset ADD CONSTRAINT FK_MediaAsset_StorageLocation FOREIGN KEY(StorageLocationCode) REFERENCES dbo.MediaStorageLocation(Code);
ALTER TABLE dbo.MediaVariant ADD CONSTRAINT FK_MediaVariant_StorageLocation FOREIGN KEY(StorageLocationCode) REFERENCES dbo.MediaStorageLocation(Code);
COMMIT;
