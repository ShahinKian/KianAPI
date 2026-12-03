SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaVariantDisposal (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 VariantId uniqueidentifier NOT NULL, LocationCode nvarchar(40) NOT NULL, ObjectPrefix nvarchar(500) NOT NULL,
 SizeBytes bigint NOT NULL CHECK(SizeBytes>0), Status nvarchar(20) NOT NULL CHECK(Status IN ('Held','Released','Deleted')),
 CreatedUtc datetimeoffset NOT NULL, EligibleUtc datetimeoffset NOT NULL, CreatedBy bigint NOT NULL,
 ResolvedUtc datetimeoffset NULL, ResolvedBy bigint NULL, RowVersion rowversion NOT NULL);
CREATE UNIQUE INDEX UX_MediaVariantDisposal_Held ON dbo.MediaVariantDisposal(TenantId,VariantId) WHERE Status='Held';
CREATE INDEX IX_MediaVariantDisposal_State ON dbo.MediaVariantDisposal(TenantId,Status,EligibleUtc);
COMMIT;
