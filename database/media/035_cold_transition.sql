SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaColdTransition (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 ReplicaId uniqueidentifier NOT NULL, Kind nvarchar(20) NOT NULL CHECK(Kind IN ('Original','HLS')),
 LocationCode nvarchar(40) NOT NULL, StorageClass nvarchar(20) NOT NULL CHECK(StorageClass IN ('GLACIER','DEEP_ARCHIVE')),
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Queued','Tagging','Tagged','Failed')),
 TaggedObjects int NOT NULL DEFAULT 0, ObjectCount int NOT NULL CHECK(ObjectCount BETWEEN 1 AND 10000),
 Attempts int NOT NULL DEFAULT 0, LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL,
 CreatedUtc datetimeoffset NOT NULL, TaggedUtc datetimeoffset NULL, CreatedBy bigint NOT NULL, Error nvarchar(100) NULL, RowVersion rowversion NOT NULL,
 CHECK(TaggedObjects BETWEEN 0 AND ObjectCount));
CREATE UNIQUE INDEX UX_MediaColdTransition_Replica ON dbo.MediaColdTransition(TenantId,Kind,ReplicaId);
CREATE INDEX IX_MediaColdTransition_Queue ON dbo.MediaColdTransition(Status,LeaseUntilUtc);
COMMIT;
