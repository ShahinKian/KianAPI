SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentCategory (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, ParentId uniqueidentifier NULL,
 Name nvarchar(200) NOT NULL, Slug nvarchar(100) NOT NULL,
 UNIQUE(TenantId,Id), UNIQUE(TenantId,Slug), CHECK(ParentId IS NULL OR ParentId<>Id),
 FOREIGN KEY(TenantId,ParentId) REFERENCES dbo.ContentCategory(TenantId,Id));
CREATE TABLE dbo.ContentCategoryLink (
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, CategoryId uniqueidentifier NOT NULL,
 PRIMARY KEY(TenantId,ContentId,CategoryId),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id),
 FOREIGN KEY(TenantId,CategoryId) REFERENCES dbo.ContentCategory(TenantId,Id));
CREATE INDEX IX_ContentCategoryLink_Category ON dbo.ContentCategoryLink(TenantId,CategoryId,ContentId);
CREATE TABLE dbo.ContentPerson (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 Name nvarchar(200) NOT NULL, Biography nvarchar(2000) NOT NULL, UNIQUE(TenantId,Id));
CREATE INDEX IX_ContentPerson_Name ON dbo.ContentPerson(TenantId,Name);
CREATE TABLE dbo.ContentCredit (
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, PersonId uniqueidentifier NOT NULL, Role nvarchar(80) NOT NULL,
 PRIMARY KEY(TenantId,ContentId,PersonId,Role),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id),
 FOREIGN KEY(TenantId,PersonId) REFERENCES dbo.ContentPerson(TenantId,Id));
CREATE TABLE dbo.ContentKeyword (
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, Value nvarchar(100) NOT NULL,
 PRIMARY KEY(TenantId,ContentId,Value),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
COMMIT;
