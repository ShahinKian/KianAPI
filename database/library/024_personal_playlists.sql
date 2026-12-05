SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PersonalPlaylist(
 TenantId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL, UserId bigint NOT NULL, Id uniqueidentifier NOT NULL,
 Title nvarchar(200) NOT NULL, UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_PersonalPlaylist PRIMARY KEY(TenantId,CenterId,UserId,Id),
 CONSTRAINT CK_PersonalPlaylist_User CHECK(UserId>0));
CREATE INDEX IX_PersonalPlaylist_List ON dbo.PersonalPlaylist(TenantId,CenterId,UserId,UpdatedUtc,Id);
CREATE TABLE dbo.PersonalPlaylistItem(
 TenantId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL, UserId bigint NOT NULL,
 PlaylistId uniqueidentifier NOT NULL, Position int NOT NULL, ContentId uniqueidentifier NOT NULL,
 CONSTRAINT PK_PersonalPlaylistItem PRIMARY KEY(TenantId,CenterId,UserId,PlaylistId,Position),
 CONSTRAINT UQ_PersonalPlaylistItem_Content UNIQUE(TenantId,CenterId,UserId,PlaylistId,ContentId),
 CONSTRAINT CK_PersonalPlaylistItem_Position CHECK(Position BETWEEN 1 AND 200),
 CONSTRAINT FK_PersonalPlaylistItem_Playlist FOREIGN KEY(TenantId,CenterId,UserId,PlaylistId)
 REFERENCES dbo.PersonalPlaylist(TenantId,CenterId,UserId,Id) ON DELETE CASCADE,
 CONSTRAINT FK_PersonalPlaylistItem_Content FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
COMMIT;
