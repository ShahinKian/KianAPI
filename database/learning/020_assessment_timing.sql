SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LearningAssessment ADD DurationMinutes int NOT NULL CONSTRAINT DF_LearningAssessment_Duration DEFAULT(0);
GO
ALTER TABLE dbo.LearningAssessment ADD CONSTRAINT CK_LearningAssessment_Duration CHECK(DurationMinutes BETWEEN 0 AND 180);
CREATE TABLE dbo.LearningAssessmentStart(
TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,AssessmentId uniqueidentifier NOT NULL,UserId bigint NOT NULL CHECK(UserId>0),
StartedUtc datetimeoffset NOT NULL,DeadlineUtc datetimeoffset NOT NULL,
CONSTRAINT CK_LearningAssessmentStart_Deadline CHECK(DeadlineUtc>StartedUtc),
PRIMARY KEY(TenantId,CourseId,AssessmentId,UserId),
FOREIGN KEY(TenantId,CourseId,AssessmentId) REFERENCES dbo.LearningAssessment(TenantId,CourseId,Id),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningEnrollment(TenantId,CourseId,UserId));
COMMIT;
