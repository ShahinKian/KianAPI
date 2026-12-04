SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.DrmPackagingJob(
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, RequestId uniqueidentifier NOT NULL,
 ContentId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL, PackageId uniqueidentifier NULL,
 ProviderCode varchar(40) NOT NULL, SourceSha256 varchar(64) NOT NULL, Scheme varchar(10) NOT NULL,
 Widevine bit NOT NULL, PlayReady bit NOT NULL, FairPlay bit NOT NULL, Status varchar(20) NOT NULL,
 CreatedUtc datetimeoffset NOT NULL, UpdatedUtc datetimeoffset NOT NULL, CreatedBy bigint NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT FK_DrmPackagingJob_Content FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id),
 CONSTRAINT FK_DrmPackagingJob_Package FOREIGN KEY(TenantId,PackageId) REFERENCES dbo.DrmPackage(TenantId,Id),
 CONSTRAINT CK_DrmPackagingJob_Scheme CHECK(Scheme IN ('cenc','cbcs') AND (Widevine=1 OR PlayReady=1 OR FairPlay=1) AND (FairPlay=0 OR Scheme='cbcs')),
 CONSTRAINT CK_DrmPackagingJob_Status CHECK((Status='Completed' AND PackageId IS NOT NULL) OR (Status IN ('Queued','Processing','Failed') AND PackageId IS NULL))
);
CREATE UNIQUE INDEX UX_DrmPackagingJob_Request ON dbo.DrmPackagingJob(TenantId,RequestId);
CREATE INDEX IX_DrmPackagingJob_Status ON dbo.DrmPackagingJob(TenantId,Status,CreatedUtc);
COMMIT;
