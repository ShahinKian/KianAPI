SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaRelocation ADD AutoCopy bit NOT NULL CONSTRAINT DF_MediaRelocation_AutoCopy DEFAULT 0,
 CopyAttempts int NOT NULL CONSTRAINT DF_MediaRelocation_CopyAttempts DEFAULT 0,
 CopyLeaseId uniqueidentifier NULL, CopyLeaseUntilUtc datetimeoffset NULL,
 DestinationVerifiedUtc datetimeoffset NULL, CopyError nvarchar(100) NULL;
GO
CREATE INDEX IX_MediaRelocation_CopyQueue ON dbo.MediaRelocation(AutoCopy,Status,CopyLeaseUntilUtc);
COMMIT;
