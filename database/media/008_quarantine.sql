SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaQuarantine (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 ObjectKey nvarchar(500) NOT NULL, ETag nvarchar(200) NOT NULL, SizeBytes bigint NOT NULL CHECK(SizeBytes>=0),
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Held','Released','Deleted')),
 CreatedUtc datetimeoffset NOT NULL, EligibleUtc datetimeoffset NOT NULL, CreatedBy bigint NOT NULL,
 ResolvedUtc datetimeoffset NULL, ResolvedBy bigint NULL, RowVersion rowversion NOT NULL);
CREATE INDEX IX_MediaQuarantine_State ON dbo.MediaQuarantine(TenantId,Status,EligibleUtc);
CREATE UNIQUE INDEX UX_MediaQuarantine_Held ON dbo.MediaQuarantine(TenantId,ObjectKey) WHERE Status='Held';
COMMIT;
