SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningPath(TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,CenterId uniqueidentifier NOT NULL,
Title nvarchar(300) NOT NULL,Culture nvarchar(32) NOT NULL,Published bit NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,Id));
CREATE INDEX IX_LearningPath_Center ON dbo.LearningPath(TenantId,CenterId,Published);
CREATE TABLE dbo.LearningPathCourse(TenantId uniqueidentifier NOT NULL,PathId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,
Position int NOT NULL CHECK(Position BETWEEN 1 AND 100),PRIMARY KEY(TenantId,PathId,CourseId),UNIQUE(TenantId,PathId,Position),
FOREIGN KEY(TenantId,PathId) REFERENCES dbo.LearningPath(TenantId,Id),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningRelease(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,LessonId uniqueidentifier NOT NULL,
DelayDays int NOT NULL CHECK(DelayDays BETWEEN 0 AND 365),PRIMARY KEY(TenantId,CourseId,LessonId),
FOREIGN KEY(TenantId,CourseId,LessonId) REFERENCES dbo.LearningLesson(TenantId,CourseId,Id));
CREATE TABLE dbo.LearningCompletion(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,UserId bigint NOT NULL,
VerifiedBy bigint NOT NULL,VerifiedUtc datetimeoffset NOT NULL,PRIMARY KEY(TenantId,CourseId,UserId),
CONSTRAINT CK_LearningCompletion_Verifier CHECK(VerifiedBy>0 AND VerifiedBy<>UserId),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningEnrollment(TenantId,CourseId,UserId));
COMMIT;
