SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD LearningCourseId uniqueidentifier NULL, LearningLessonId uniqueidentifier NULL;
GO
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_LearningScope CHECK ((LearningCourseId IS NULL AND LearningLessonId IS NULL) OR (LearningCourseId IS NOT NULL AND LearningLessonId IS NOT NULL AND DrmPackageId IS NULL));
COMMIT;
