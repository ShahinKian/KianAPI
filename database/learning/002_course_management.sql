SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningInstructor(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,
UserId bigint NOT NULL CHECK(UserId>0),[Role] nvarchar(20) NOT NULL CHECK([Role] IN('Instructor','Assistant')),
DisplayName nvarchar(200) NOT NULL,PRIMARY KEY(TenantId,CourseId,UserId),
FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningPrerequisite(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,RequiredCourseId uniqueidentifier NOT NULL,
PRIMARY KEY(TenantId,CourseId,RequiredCourseId),CHECK(CourseId<>RequiredCourseId),
FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id),
FOREIGN KEY(TenantId,RequiredCourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningModuleTranslation(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,ModuleId uniqueidentifier NOT NULL,
Culture nvarchar(32) NOT NULL,Title nvarchar(300) NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,ModuleId,Culture),
FOREIGN KEY(TenantId,CourseId,ModuleId) REFERENCES dbo.LearningModule(TenantId,CourseId,Id));
CREATE TABLE dbo.LearningLessonTranslation(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,LessonId uniqueidentifier NOT NULL,
Culture nvarchar(32) NOT NULL,Title nvarchar(300) NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,LessonId,Culture),
FOREIGN KEY(TenantId,CourseId,LessonId) REFERENCES dbo.LearningLesson(TenantId,CourseId,Id));
COMMIT;
