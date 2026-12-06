SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningCertificate(
TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,UserId bigint NOT NULL,
CourseTitle nvarchar(300) NOT NULL,Culture nvarchar(32) NOT NULL,CompletedUtc datetimeoffset NOT NULL,
IssuedUtc datetimeoffset NOT NULL,IssuedBy bigint NOT NULL,RevokedUtc datetimeoffset NULL,RevokedBy bigint NULL,RevocationReason nvarchar(500) NULL,
PRIMARY KEY(TenantId,Id),UNIQUE(TenantId,CourseId,UserId),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningCompletion(TenantId,CourseId,UserId),
CONSTRAINT CK_LearningCertificate_Issuer CHECK(IssuedBy>0 AND IssuedBy<>UserId AND IssuedUtc>=CompletedUtc),
CONSTRAINT CK_LearningCertificate_Revoke CHECK((RevokedUtc IS NULL AND RevokedBy IS NULL AND RevocationReason IS NULL) OR
(RevokedUtc IS NOT NULL AND RevokedUtc>=IssuedUtc AND RevokedBy IS NOT NULL AND RevokedBy>0 AND RevocationReason IS NOT NULL)));
CREATE INDEX IX_LearningCertificate_Student ON dbo.LearningCertificate(TenantId,UserId,IssuedUtc);
COMMIT;
