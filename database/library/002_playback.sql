SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PlaybackSession (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL,
 ContentId uniqueidentifier NOT NULL, UserId bigint NOT NULL, MediaKind nvarchar(20) NOT NULL,
 DurationSeconds int NOT NULL CHECK(DurationSeconds>0), PositionSeconds int NOT NULL CHECK(PositionSeconds>=0),
 StartedUtc datetimeoffset NOT NULL, LastSeenUtc datetimeoffset NOT NULL, ExpiresUtc datetimeoffset NOT NULL,
 EndedUtc datetimeoffset NULL, RowVersion rowversion NOT NULL,
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
CREATE INDEX IX_PlaybackSession_User ON dbo.PlaybackSession(TenantId,UserId,ExpiresUtc);
COMMIT;
