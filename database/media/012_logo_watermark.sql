SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaWatermarkPolicy ADD LogoAssetId uniqueidentifier NULL, LogoWidthPercent int NOT NULL CONSTRAINT DF_MediaWatermarkPolicy_LogoWidth DEFAULT 15;
GO
ALTER TABLE dbo.MediaWatermarkPolicy ADD CONSTRAINT CK_MediaWatermarkPolicy_LogoWidth CHECK(LogoWidthPercent BETWEEN 5 AND 30);
ALTER TABLE dbo.MediaWatermarkPolicy ADD CONSTRAINT FK_MediaWatermarkPolicy_Logo FOREIGN KEY(TenantId,LogoAssetId) REFERENCES dbo.MediaAsset(TenantId,Id);
COMMIT;
