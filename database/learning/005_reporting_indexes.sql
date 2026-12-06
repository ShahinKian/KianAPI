SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE INDEX IX_LearningOrder_FulfilledReport ON dbo.LearningOrder(TenantId,Status,FulfilledUtc) INCLUDE(CourseId,Currency,Amount);
CREATE INDEX IX_LearningOrder_PendingReport ON dbo.LearningOrder(TenantId,Status,ExpiresUtc) INCLUDE(CourseId,CreatedUtc);
CREATE INDEX IX_LearningProgress_User ON dbo.LearningProgress(TenantId,CourseId,UserId) INCLUDE([Percent]);
COMMIT;
