SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.ClassroomCapture ADD ImportRecordingId uniqueidentifier NULL,ImportReservedUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.ClassroomCapture ADD CONSTRAINT FK_ClassroomCapture_ImportRecording FOREIGN KEY(TenantId,CourseId,SessionId,ImportRecordingId) REFERENCES dbo.ClassroomRecording(TenantId,CourseId,SessionId,Id);
ALTER TABLE dbo.ClassroomCapture ADD CONSTRAINT CK_ClassroomCapture_Import CHECK((ImportRecordingId IS NULL AND ImportReservedUtc IS NULL) OR (ImportRecordingId IS NOT NULL AND ImportReservedUtc IS NOT NULL AND TerminalStatus IS NOT NULL AND TerminalStatus=3));
COMMIT;
