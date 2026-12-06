SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaAsset ADD DurationMilliseconds bigint NULL, Width int NULL, Height int NULL, Sha256 nvarchar(64) NULL;
GO
ALTER TABLE dbo.MediaAsset ADD CONSTRAINT CK_MediaAsset_Duration CHECK(DurationMilliseconds IS NULL OR DurationMilliseconds>0);
CREATE INDEX IX_MediaAsset_Tenant_Hash ON dbo.MediaAsset(TenantId,Sha256);
COMMIT;
