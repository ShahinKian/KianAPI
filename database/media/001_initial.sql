SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaAsset (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 ContentId uniqueidentifier NOT NULL, Name nvarchar(255) NOT NULL, ContentType nvarchar(100) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(20) NOT NULL,
 StorageKey nvarchar(500) NOT NULL, CreatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL);
CREATE INDEX IX_MediaAsset_Tenant_Content ON dbo.MediaAsset(TenantId,ContentId);
CREATE TABLE dbo.MediaOutbox (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 Type nvarchar(100) NOT NULL, Payload nvarchar(max) NOT NULL, CreatedUtc datetimeoffset NOT NULL,
 PublishedUtc datetimeoffset NULL, Attempts int NOT NULL, NextAttemptUtc datetimeoffset NOT NULL,
 LeaseId uniqueidentifier NULL, LeaseUntilUtc datetimeoffset NULL);
CREATE INDEX IX_MediaOutbox_Pending ON dbo.MediaOutbox(PublishedUtc,NextAttemptUtc);
COMMIT;
