SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningCourse(TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,CenterId uniqueidentifier NOT NULL,
Title nvarchar(300) NOT NULL,Description nvarchar(4000) NOT NULL,Culture nvarchar(32) NOT NULL,Status nvarchar(20) NOT NULL,
CreatedUtc datetimeoffset NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,Id),CHECK(Status IN('Draft','Published','Archived')));
CREATE INDEX IX_LearningCourse_Center ON dbo.LearningCourse(TenantId,CenterId,Status);
CREATE TABLE dbo.LearningCourseTranslation(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Culture nvarchar(32) NOT NULL,
Title nvarchar(300) NOT NULL,Description nvarchar(4000) NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,Culture),
FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningModule(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
Title nvarchar(300) NOT NULL,Position int NOT NULL CHECK(Position BETWEEN 1 AND 1000),PRIMARY KEY(TenantId,CourseId,Id),
UNIQUE(TenantId,CourseId,Position),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningLesson(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
ModuleId uniqueidentifier NOT NULL,Title nvarchar(300) NOT NULL,Kind nvarchar(20) NOT NULL,ContentId uniqueidentifier NULL,
Position int NOT NULL CHECK(Position BETWEEN 1 AND 1000),PRIMARY KEY(TenantId,CourseId,Id),UNIQUE(TenantId,CourseId,ModuleId,Position),
FOREIGN KEY(TenantId,CourseId,ModuleId) REFERENCES dbo.LearningModule(TenantId,CourseId,Id),
CHECK((Kind IN('Audio','Video') AND ContentId IS NOT NULL) OR (Kind='Offline' AND ContentId IS NULL)));
CREATE TABLE dbo.LearningEnrollment(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,UserId bigint NOT NULL CHECK(UserId>0),
StartsUtc datetimeoffset NOT NULL,EndsUtc datetimeoffset NOT NULL,RevokedUtc datetimeoffset NULL,RowVersion rowversion NOT NULL,
PRIMARY KEY(TenantId,CourseId,UserId),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id),CHECK(EndsUtc>StartsUtc));
CREATE TABLE dbo.LearningProgress(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,LessonId uniqueidentifier NOT NULL,
UserId bigint NOT NULL,[Percent] int NOT NULL CHECK([Percent] BETWEEN 0 AND 100),UpdatedUtc datetimeoffset NOT NULL,
PRIMARY KEY(TenantId,CourseId,LessonId,UserId),FOREIGN KEY(TenantId,CourseId,LessonId) REFERENCES dbo.LearningLesson(TenantId,CourseId,Id),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningEnrollment(TenantId,CourseId,UserId));
COMMIT;
