SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PersonalLibraryItem(
 TenantId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL, UserId bigint NOT NULL,
 Kind varchar(16) NOT NULL, ContentId uniqueidentifier NOT NULL, CreatedUtc datetimeoffset NOT NULL,
 CONSTRAINT PK_PersonalLibraryItem PRIMARY KEY(TenantId,CenterId,UserId,Kind,ContentId),
 CONSTRAINT CK_PersonalLibraryItem_Kind CHECK(Kind IN ('favorites','watchlist') AND UserId>0),
 CONSTRAINT FK_PersonalLibraryItem_Content FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
CREATE INDEX IX_PersonalLibraryItem_List ON dbo.PersonalLibraryItem(TenantId,CenterId,UserId,Kind,CreatedUtc,ContentId);
COMMIT;
