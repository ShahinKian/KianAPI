SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaRelocation (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 SourceCode nvarchar(40) NOT NULL, DestinationCode nvarchar(40) NOT NULL, Sha256 nvarchar(64) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(30) NOT NULL CHECK(Status IN ('PendingVerification','Promoted','Released')),
 CreatedUtc datetimeoffset NOT NULL, PromotedUtc datetimeoffset NULL, SourceReleasedUtc datetimeoffset NULL,
 CreatedBy bigint NOT NULL, RowVersion rowversion NOT NULL, CHECK(SourceCode<>DestinationCode),
 FOREIGN KEY(TenantId,AssetId) REFERENCES dbo.MediaAsset(TenantId,Id),
 FOREIGN KEY(SourceCode) REFERENCES dbo.MediaStorageLocation(Code),
 FOREIGN KEY(DestinationCode) REFERENCES dbo.MediaStorageLocation(Code));
CREATE UNIQUE INDEX UX_MediaRelocation_Open ON dbo.MediaRelocation(TenantId,AssetId) WHERE Status<>'Released';
CREATE INDEX IX_MediaRelocation_Destination ON dbo.MediaRelocation(Status,DestinationCode);
COMMIT;
