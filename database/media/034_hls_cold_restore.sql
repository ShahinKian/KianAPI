SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.HlsColdRestore (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 VariantId uniqueidentifier NOT NULL, ReplicaId uniqueidentifier NOT NULL, LocationCode nvarchar(40) NOT NULL,
 ObjectPrefix nvarchar(500) NOT NULL, SizeBytes bigint NOT NULL CHECK(SizeBytes>0),
 ObjectCount int NOT NULL CHECK(ObjectCount BETWEEN 1 AND 10000), ReadyObjects int NOT NULL DEFAULT 0,
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Queued','Restoring','Available','Expired','Failed')),
 Days int NOT NULL CHECK(Days BETWEEN 1 AND 7), Tier nvarchar(20) NOT NULL CHECK(Tier IN ('Standard','Bulk')),
 Attempts int NOT NULL DEFAULT 0, LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 NextCheckUtc datetimeoffset NOT NULL, CreatedUtc datetimeoffset NOT NULL, AvailableUntilUtc datetimeoffset NULL,
 CreatedBy bigint NOT NULL, Error nvarchar(100) NULL, RowVersion rowversion NOT NULL,
 CHECK(ReadyObjects BETWEEN 0 AND ObjectCount));
CREATE UNIQUE INDEX UX_HlsColdRestore_Open ON dbo.HlsColdRestore(TenantId,ReplicaId) WHERE Status IN ('Queued','Restoring','Available');
CREATE INDEX IX_HlsColdRestore_Queue ON dbo.HlsColdRestore(Status,NextCheckUtc,LeaseUntilUtc);
COMMIT;
