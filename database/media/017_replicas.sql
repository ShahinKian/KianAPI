SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaReplica (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 SourceCode nvarchar(40) NOT NULL, DestinationCode nvarchar(40) NOT NULL, Sha256 nvarchar(64) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(20) NOT NULL CHECK(Status IN ('Queued','Copying','Verified','Failed')),
 Attempts int NOT NULL CHECK(Attempts>=0), LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 CreatedUtc datetimeoffset NOT NULL, VerifiedUtc datetimeoffset NULL, CreatedBy bigint NOT NULL, Error nvarchar(100) NULL,
 RowVersion rowversion NOT NULL, CHECK(SourceCode<>DestinationCode),
 UNIQUE(TenantId,AssetId,DestinationCode),
 FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id),
 FOREIGN KEY(SourceCode) REFERENCES dbo.MediaStorageLocation(Code),
 FOREIGN KEY(DestinationCode) REFERENCES dbo.MediaStorageLocation(Code));
CREATE INDEX IX_MediaReplica_Queue ON dbo.MediaReplica(Status,LeaseUntilUtc);
CREATE INDEX IX_MediaReplica_Destination ON dbo.MediaReplica(DestinationCode);
COMMIT;
