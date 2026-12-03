SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaCaption (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 Language nvarchar(20) NOT NULL, Label nvarchar(80) NOT NULL, WebVtt nvarchar(max) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0 AND SizeBytes<=1048576), CreatedUtc datetimeoffset NOT NULL,
 RowVersion rowversion NOT NULL, UNIQUE(TenantId,AssetId,Language),
 FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id));
COMMIT;
