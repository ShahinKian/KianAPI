SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomLiveLink(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,ChannelId uniqueidentifier NOT NULL,
PRIMARY KEY(TenantId,CourseId,SessionId),UNIQUE(TenantId,ChannelId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id));
COMMIT;
