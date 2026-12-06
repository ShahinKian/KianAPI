SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LearningCompletion ADD RevokedUtc datetimeoffset NULL,RevokedBy bigint NULL,RevocationReason nvarchar(500) NULL;
GO
ALTER TABLE dbo.LearningCompletion ADD CONSTRAINT CK_LearningCompletion_Revocation CHECK(
(RevokedUtc IS NULL AND RevokedBy IS NULL AND RevocationReason IS NULL) OR
(RevokedUtc IS NOT NULL AND RevokedUtc>=VerifiedUtc AND RevokedBy IS NOT NULL AND RevokedBy>0 AND RevocationReason IS NOT NULL));
COMMIT;
