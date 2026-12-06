SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.ClassroomParticipation ADD RevokedUtc datetimeoffset NULL, RuntimeCheckUtc datetimeoffset NULL,
    IssuedHost bit NOT NULL CONSTRAINT DF_ClassroomParticipation_IssuedHost DEFAULT(0),
    IssuedPublish bit NOT NULL CONSTRAINT DF_ClassroomParticipation_IssuedPublish DEFAULT(0);
GO
CREATE INDEX IX_ClassroomParticipation_RuntimeCheck ON dbo.ClassroomParticipation(RuntimeCheckUtc,TenantId,CourseId,SessionId,UserId);
COMMIT;
