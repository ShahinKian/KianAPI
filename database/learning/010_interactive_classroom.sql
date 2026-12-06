SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomInteractivePolicy(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,
Enabled bit NOT NULL,StudentPublish bit NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,SessionId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id));
CREATE TABLE dbo.ClassroomParticipation(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,
UserId bigint NOT NULL CHECK(UserId>0),FirstGrantUtc datetimeoffset NOT NULL,LastGrantUtc datetimeoffset NOT NULL,HandRaised bit NOT NULL,
PRIMARY KEY(TenantId,CourseId,SessionId,UserId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id),
CONSTRAINT CK_ClassroomParticipation_Time CHECK(LastGrantUtc>=FirstGrantUtc));
COMMIT;
