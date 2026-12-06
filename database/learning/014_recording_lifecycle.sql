SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.ClassroomRecording ADD WithdrawnUtc datetimeoffset NULL,WithdrawnBy bigint NULL,WithdrawalReason nvarchar(500) NULL,ArchivedUtc datetimeoffset NULL,CleanupCheckUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.ClassroomRecording ADD CONSTRAINT CK_ClassroomRecording_Withdrawal CHECK(
(WithdrawnUtc IS NULL AND WithdrawnBy IS NULL AND WithdrawalReason IS NULL) OR
(WithdrawnUtc IS NOT NULL AND WithdrawnUtc>=RequestedUtc AND WithdrawalReason IS NOT NULL AND (WithdrawnBy IS NULL OR WithdrawnBy>0)));
CREATE INDEX IX_ClassroomRecording_Expiry ON dbo.ClassroomRecording(RetainUntilUtc,WithdrawnUtc);
CREATE INDEX IX_ClassroomRecording_Cleanup ON dbo.ClassroomRecording(CleanupCheckUtc,ArchivedUtc);
COMMIT;
