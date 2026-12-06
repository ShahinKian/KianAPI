SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomCapture(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL UNIQUE,
RequestedBy bigint NOT NULL CHECK(RequestedBy>0),RequestedUtc datetimeoffset NOT NULL,UpdatedUtc datetimeoffset NOT NULL,
State nvarchar(20) NOT NULL CHECK(State IN('Starting','Uncertain','Accepted','Stopping','StopUncertain','StopAccepted')),
ProviderId nvarchar(100) NULL,PRIMARY KEY(TenantId,CourseId,SessionId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id),
CHECK(UpdatedUtc>=RequestedUtc),
CHECK((State IN('Starting','Uncertain') AND ProviderId IS NULL) OR (State IN('Accepted','Stopping','StopUncertain','StopAccepted') AND ProviderId IS NOT NULL)));
COMMIT;
