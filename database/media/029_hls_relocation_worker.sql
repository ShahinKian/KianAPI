SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaVariantRelocation ADD AutoCopy bit NOT NULL CONSTRAINT DF_MediaVariantRelocation_AutoCopy DEFAULT 0,
 CopyAttempts int NOT NULL CONSTRAINT DF_MediaVariantRelocation_CopyAttempts DEFAULT 0,
 CopyLeaseId uniqueidentifier NULL, CopyLeaseUntilUtc datetimeoffset NULL,
 DestinationVerifiedUtc datetimeoffset NULL, CopyError nvarchar(100) NULL;
GO
CREATE INDEX IX_MediaVariantRelocation_CopyQueue ON dbo.MediaVariantRelocation(AutoCopy,Status,CopyLeaseUntilUtc);
COMMIT;
