SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomPresenceEvent(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,
UserId bigint NOT NULL,EventId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,ParticipantSid nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
Kind nvarchar(20) NOT NULL CHECK(Kind IN('Joined','Left')),OccurredUtc datetimeoffset NOT NULL,ReceivedUtc datetimeoffset NOT NULL,
PRIMARY KEY(TenantId,CourseId,SessionId,EventId),
FOREIGN KEY(TenantId,CourseId,SessionId,UserId) REFERENCES dbo.ClassroomParticipation(TenantId,CourseId,SessionId,UserId));
CREATE INDEX IX_ClassroomPresenceEvent_UserTime ON dbo.ClassroomPresenceEvent(TenantId,CourseId,SessionId,UserId,OccurredUtc);
COMMIT;
