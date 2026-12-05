SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LibraryContentTranslation(
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, Culture varchar(64) NOT NULL,
 Title nvarchar(300) NOT NULL, Description nvarchar(4000) NOT NULL, SeoTitle nvarchar(300) NOT NULL, SeoDescription nvarchar(500) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_LibraryContentTranslation PRIMARY KEY(TenantId,ContentId,Culture),
 CONSTRAINT FK_LibraryContentTranslation_Parent FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
CREATE TABLE dbo.ContentCategoryTranslation(
 TenantId uniqueidentifier NOT NULL, CategoryId uniqueidentifier NOT NULL, Culture varchar(64) NOT NULL,
 Name nvarchar(200) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_ContentCategoryTranslation PRIMARY KEY(TenantId,CategoryId,Culture),
 CONSTRAINT FK_ContentCategoryTranslation_Parent FOREIGN KEY(TenantId,CategoryId) REFERENCES dbo.ContentCategory(TenantId,Id));
CREATE TABLE dbo.ContentPersonTranslation(
 TenantId uniqueidentifier NOT NULL, PersonId uniqueidentifier NOT NULL, Culture varchar(64) NOT NULL,
 Name nvarchar(200) NOT NULL, Biography nvarchar(2000) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_ContentPersonTranslation PRIMARY KEY(TenantId,PersonId,Culture),
 CONSTRAINT FK_ContentPersonTranslation_Parent FOREIGN KEY(TenantId,PersonId) REFERENCES dbo.ContentPerson(TenantId,Id));
COMMIT;
