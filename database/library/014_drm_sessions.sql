SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackage ADD CONSTRAINT AK_DrmPackage_Tenant_Id UNIQUE(TenantId,Id);
ALTER TABLE dbo.PlaybackSession ADD DrmPackageId uniqueidentifier NULL,DrmPolicyRevision uniqueidentifier NULL,DrmSystem varchar(20) NULL;
GO
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT FK_PlaybackSession_DrmPackage FOREIGN KEY(TenantId,DrmPackageId) REFERENCES dbo.DrmPackage(TenantId,Id);
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_Drm CHECK(
 (DrmPackageId IS NULL AND DrmPolicyRevision IS NULL AND DrmSystem IS NULL) OR
 (DrmPackageId IS NOT NULL AND DrmPolicyRevision IS NOT NULL AND DrmSystem IS NOT NULL AND DrmSystem IN ('Widevine','PlayReady','FairPlay')
 AND AssetId IS NOT NULL AND HlsVariantId IS NULL AND HlsKeyVersion IS NULL AND EmbeddedWatermarkRequired=0));
CREATE INDEX IX_PlaybackSession_DrmPackage ON dbo.PlaybackSession(TenantId,DrmPackageId,ExpiresUtc);
COMMIT;
