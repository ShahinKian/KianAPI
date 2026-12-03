SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaVariant ADD CONSTRAINT AK_MediaVariant_Tenant_Asset_Id UNIQUE(TenantId,AssetId,Id);
CREATE TABLE dbo.MediaVariantReplica (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 VariantId uniqueidentifier NOT NULL, SourceCode nvarchar(40) NOT NULL, DestinationCode nvarchar(40) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(20) NOT NULL CHECK(Status IN ('Queued','Copying','Verified','Failed')),
 Attempts int NOT NULL CHECK(Attempts>=0), LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 CreatedUtc datetimeoffset NOT NULL, VerifiedUtc datetimeoffset NULL, ObjectCount int NOT NULL CHECK(ObjectCount>=0),
 Error nvarchar(100) NULL, RowVersion rowversion NOT NULL, CHECK(SourceCode<>DestinationCode),
 UNIQUE(TenantId,VariantId,DestinationCode),
 FOREIGN KEY(TenantId,AssetId,VariantId) REFERENCES dbo.MediaVariant(TenantId,AssetId,Id),
 FOREIGN KEY(SourceCode) REFERENCES dbo.MediaStorageLocation(Code),
 FOREIGN KEY(DestinationCode) REFERENCES dbo.MediaStorageLocation(Code));
CREATE INDEX IX_MediaVariantReplica_Queue ON dbo.MediaVariantReplica(Status,LeaseUntilUtc);
CREATE INDEX IX_MediaVariantReplica_Destination ON dbo.MediaVariantReplica(DestinationCode);
COMMIT;
