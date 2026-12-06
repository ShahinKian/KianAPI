SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.ClassroomCapture ADD TerminalEvidenceUtc datetimeoffset NULL,TerminalStatus int NULL,ReportedBytes bigint NULL;
GO
ALTER TABLE dbo.ClassroomCapture ADD CONSTRAINT CK_ClassroomCapture_TerminalEvidence CHECK(
(TerminalEvidenceUtc IS NULL AND TerminalStatus IS NULL AND ReportedBytes IS NULL) OR
(TerminalEvidenceUtc IS NOT NULL AND TerminalStatus IS NOT NULL AND TerminalStatus IN(3,4,5,6) AND ProviderId IS NOT NULL AND
((TerminalStatus=3 AND ReportedBytes IS NOT NULL AND ReportedBytes>0) OR (TerminalStatus IN(4,5,6) AND ReportedBytes IS NULL))));
COMMIT;
