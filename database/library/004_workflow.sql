SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentRevision (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL, Action nvarchar(30) NOT NULL, SnapshotJson nvarchar(max) NOT NULL CHECK(ISJSON(SnapshotJson)=1),
 Note nvarchar(1000) NOT NULL, CreatedUtc datetimeoffset NOT NULL,
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
CREATE INDEX IX_ContentRevision_History ON dbo.ContentRevision(TenantId,ContentId,CreatedUtc);
COMMIT;
