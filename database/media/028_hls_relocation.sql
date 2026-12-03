SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaVariantRelocation (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 VariantId uniqueidentifier NOT NULL, ReplicaId uniqueidentifier NOT NULL,
 SourceCode nvarchar(40) NOT NULL, DestinationCode nvarchar(40) NOT NULL, ObjectPrefix nvarchar(500) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(20) NOT NULL CHECK(Status IN ('Pending','Promoted','Released')),
 CreatedUtc datetimeoffset NOT NULL, PromotedUtc datetimeoffset NULL, ReleasedUtc datetimeoffset NULL,
 CreatedBy bigint NOT NULL, RowVersion rowversion NOT NULL, CHECK(SourceCode<>DestinationCode));
CREATE UNIQUE INDEX UX_MediaVariantRelocation_Open ON dbo.MediaVariantRelocation(TenantId,VariantId) WHERE Status<>'Released';
CREATE INDEX IX_MediaVariantRelocation_Destination ON dbo.MediaVariantRelocation(Status,DestinationCode);
COMMIT;
