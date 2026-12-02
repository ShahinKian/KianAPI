SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.Brand (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 Name nvarchar(200) NOT NULL, Slug nvarchar(100) NOT NULL, Active bit NOT NULL,
 UNIQUE(TenantId,Id), UNIQUE(TenantId,Slug));
CREATE TABLE dbo.BrandCenter (
 TenantId uniqueidentifier NOT NULL, BrandId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL,
 PRIMARY KEY(TenantId,BrandId,CenterId),
 FOREIGN KEY(TenantId,BrandId) REFERENCES dbo.Brand(TenantId,Id));
CREATE TABLE dbo.LibraryContent (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 Title nvarchar(300) NOT NULL, Description nvarchar(4000) NOT NULL,
 Kind nvarchar(40) NOT NULL, Structure nvarchar(20) NOT NULL, MediaKind nvarchar(20) NOT NULL,
 Language nvarchar(15) NOT NULL, Status nvarchar(20) NOT NULL,
 DurationMilliseconds bigint NULL CHECK(DurationMilliseconds >= 0),
 CreatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL, UNIQUE(TenantId,Id));
CREATE INDEX IX_LibraryContent_Tenant_Status_Date ON dbo.LibraryContent(TenantId,Status,CreatedUtc);
CREATE TABLE dbo.LibraryPublication (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
 ContentId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL,
 StartUtc datetimeoffset NOT NULL, EndUtc datetimeoffset NULL, Enabled bit NOT NULL,
 CHECK(EndUtc IS NULL OR EndUtc > StartUtc), UNIQUE(TenantId,CenterId,ContentId),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
CREATE TABLE dbo.LibraryRelation (
 TenantId uniqueidentifier NOT NULL, ParentId uniqueidentifier NOT NULL, ChildId uniqueidentifier NOT NULL,
 Position int NOT NULL CHECK(Position >= 0), CHECK(ParentId <> ChildId),
 PRIMARY KEY(TenantId,ParentId,ChildId),
 FOREIGN KEY(TenantId,ParentId) REFERENCES dbo.LibraryContent(TenantId,Id),
 FOREIGN KEY(TenantId,ChildId) REFERENCES dbo.LibraryContent(TenantId,Id));
COMMIT;
