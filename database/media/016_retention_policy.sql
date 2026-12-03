SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaRetentionPolicy (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY,
 RetiredVariantDays int NOT NULL CHECK(RetiredVariantDays BETWEEN 7 AND 3650),
 ArchiveCandidateDays int NOT NULL CHECK(ArchiveCandidateDays BETWEEN 30 AND 3650),
 RowVersion rowversion NOT NULL);
COMMIT;
