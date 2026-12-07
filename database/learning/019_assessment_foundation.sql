SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningAssessment(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
Title nvarchar(300) NOT NULL,Status nvarchar(20) NOT NULL CHECK(Status IN('Draft','Published')),PassPercent int NOT NULL CHECK(PassPercent BETWEEN 1 AND 100),
RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,Id),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningQuestion(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,AssessmentId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
Prompt nvarchar(2000) NOT NULL,OptionsJson nvarchar(4000) NOT NULL CHECK(ISJSON(OptionsJson)=1),CorrectIndex int NOT NULL CHECK(CorrectIndex BETWEEN 0 AND 5),
PRIMARY KEY(TenantId,CourseId,AssessmentId,Id),FOREIGN KEY(TenantId,CourseId,AssessmentId) REFERENCES dbo.LearningAssessment(TenantId,CourseId,Id));
CREATE TABLE dbo.LearningAssessmentAttempt(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,AssessmentId uniqueidentifier NOT NULL,
UserId bigint NOT NULL CHECK(UserId>0),AnswersJson nvarchar(4000) NOT NULL CHECK(ISJSON(AnswersJson)=1),ScorePercent int NOT NULL CHECK(ScorePercent BETWEEN 0 AND 100),SubmittedUtc datetimeoffset NOT NULL,
PRIMARY KEY(TenantId,CourseId,AssessmentId,UserId),FOREIGN KEY(TenantId,CourseId,AssessmentId) REFERENCES dbo.LearningAssessment(TenantId,CourseId,Id),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningEnrollment(TenantId,CourseId,UserId));
COMMIT;
