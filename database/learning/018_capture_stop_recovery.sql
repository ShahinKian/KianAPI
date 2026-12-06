SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.ClassroomCapture ADD AutomaticStopAttempts int NOT NULL CONSTRAINT DF_ClassroomCapture_StopAttempts DEFAULT(0),NextStopCheckUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.ClassroomCapture ADD CONSTRAINT CK_ClassroomCapture_StopAttempts CHECK(AutomaticStopAttempts BETWEEN 0 AND 12);
CREATE INDEX IX_ClassroomCapture_StopRecovery ON dbo.ClassroomCapture(TerminalEvidenceUtc,NextStopCheckUtc,AutomaticStopAttempts);
COMMIT;
