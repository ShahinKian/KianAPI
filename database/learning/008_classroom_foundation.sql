SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomSession(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
Title nvarchar(300) NOT NULL,Culture nvarchar(32) NOT NULL,Mode nvarchar(20) NOT NULL,Venue nvarchar(500) NULL,
StartsUtc datetimeoffset NOT NULL,EndsUtc datetimeoffset NOT NULL,Capacity int NOT NULL CHECK(Capacity BETWEEN 1 AND 1000),
Status nvarchar(20) NOT NULL CHECK(Status IN('Scheduled','Cancelled','Completed')),RowVersion rowversion NOT NULL,
PRIMARY KEY(TenantId,CourseId,Id),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id),
CONSTRAINT CK_ClassroomSession_Time CHECK(EndsUtc>StartsUtc),
CONSTRAINT CK_ClassroomSession_Mode CHECK((Mode='Online' AND Venue IS NULL) OR (Mode IN('Physical','Hybrid') AND Venue IS NOT NULL)));
CREATE INDEX IX_ClassroomSession_Schedule ON dbo.ClassroomSession(TenantId,CourseId,StartsUtc);
CREATE TABLE dbo.ClassroomSeat(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,
UserId bigint NOT NULL,ReservedUtc datetimeoffset NOT NULL,PRIMARY KEY(TenantId,CourseId,SessionId,UserId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id),
FOREIGN KEY(TenantId,CourseId,UserId) REFERENCES dbo.LearningEnrollment(TenantId,CourseId,UserId));
CREATE TABLE dbo.ClassroomAttendance(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,
UserId bigint NOT NULL,Present bit NOT NULL,RecordedBy bigint NOT NULL,RecordedUtc datetimeoffset NOT NULL,RowVersion rowversion NOT NULL,
PRIMARY KEY(TenantId,CourseId,SessionId,UserId),
FOREIGN KEY(TenantId,CourseId,SessionId,UserId) REFERENCES dbo.ClassroomSeat(TenantId,CourseId,SessionId,UserId),
CONSTRAINT CK_ClassroomAttendance_Recorder CHECK(RecordedBy>0 AND RecordedBy<>UserId));
COMMIT;
