SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaColdRestore (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 ReplicaId uniqueidentifier NOT NULL, LocationCode nvarchar(40) NOT NULL, ObjectKey nvarchar(500) NOT NULL,
 Sha256 nvarchar(64) NOT NULL, SizeBytes bigint NOT NULL CHECK(SizeBytes>0),
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Queued','Restoring','Available','Expired','Failed')),
 Days int NOT NULL CHECK(Days BETWEEN 1 AND 7), Tier nvarchar(20) NOT NULL CHECK(Tier IN ('Standard','Bulk')),
 Attempts int NOT NULL DEFAULT 0, LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 NextCheckUtc datetimeoffset NOT NULL, CreatedUtc datetimeoffset NOT NULL, AvailableUntilUtc datetimeoffset NULL,
 VerifiedUtc datetimeoffset NULL, CreatedBy bigint NOT NULL, Error nvarchar(100) NULL, RowVersion rowversion NOT NULL);
CREATE UNIQUE INDEX UX_MediaColdRestore_Open ON dbo.MediaColdRestore(TenantId,ReplicaId) WHERE Status IN ('Queued','Restoring','Available');
CREATE INDEX IX_MediaColdRestore_Queue ON dbo.MediaColdRestore(Status,NextCheckUtc,LeaseUntilUtc);
COMMIT;
