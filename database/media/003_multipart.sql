SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaMultipartUpload (
 TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL, UploadId nvarchar(1024) NOT NULL,
 PartSizeBytes bigint NOT NULL CHECK(PartSizeBytes>=5242880), ExpiresUtc datetimeoffset NOT NULL,
 CreatedBy bigint NOT NULL, RowVersion rowversion NOT NULL, PRIMARY KEY(TenantId,AssetId),
 FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id));
CREATE INDEX IX_MediaMultipartUpload_Expires ON dbo.MediaMultipartUpload(ExpiresUtc);
COMMIT;
