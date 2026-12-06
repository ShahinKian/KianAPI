SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ClassroomRecording(TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,SessionId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,
ContentId uniqueidentifier NOT NULL,RequestedBy bigint NOT NULL CHECK(RequestedBy>0),RequestedUtc datetimeoffset NOT NULL,RetainUntilUtc datetimeoffset NOT NULL,
Status nvarchar(20) NOT NULL,AssetId uniqueidentifier NULL,ReviewedUtc datetimeoffset NULL,ReviewedBy bigint NULL,RowVersion rowversion NOT NULL,
PRIMARY KEY(TenantId,CourseId,SessionId,Id),UNIQUE(TenantId,ContentId),
FOREIGN KEY(TenantId,CourseId,SessionId) REFERENCES dbo.ClassroomSession(TenantId,CourseId,Id),
CONSTRAINT CK_ClassroomRecording_Retention CHECK(RetainUntilUtc>RequestedUtc),
CONSTRAINT CK_ClassroomRecording_State CHECK((Status IN('Requested','Cancelled') AND AssetId IS NULL AND ReviewedUtc IS NULL AND ReviewedBy IS NULL)
OR (Status='Reviewed' AND AssetId IS NOT NULL AND ReviewedUtc IS NOT NULL AND ReviewedUtc>=RequestedUtc AND ReviewedBy IS NOT NULL AND ReviewedBy>0 AND ReviewedBy<>RequestedBy)));
CREATE UNIQUE INDEX UX_ClassroomRecording_Asset ON dbo.ClassroomRecording(TenantId,AssetId) WHERE AssetId IS NOT NULL;
COMMIT;
