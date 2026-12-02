SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantPortal (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, Title nvarchar(200) NOT NULL, LogoKey nvarchar(500) NOT NULL,
 ThemeJson nvarchar(max) NOT NULL CHECK(ISJSON(ThemeJson)=1), SeoDescription nvarchar(500) NOT NULL, RowVersion rowversion NOT NULL);
CREATE TABLE dbo.PortalDomain (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Host nvarchar(253) NOT NULL UNIQUE,
 Verified bit NOT NULL, CreatedUtc datetimeoffset NOT NULL, FOREIGN KEY(TenantId) REFERENCES dbo.TenantPortal(TenantId));
CREATE TABLE dbo.PortalPage (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Slug nvarchar(100) NOT NULL,
 Title nvarchar(200) NOT NULL, LayoutJson nvarchar(max) NOT NULL CHECK(ISJSON(LayoutJson)=1), Published bit NOT NULL,
 UNIQUE(TenantId,Slug), FOREIGN KEY(TenantId) REFERENCES dbo.TenantPortal(TenantId));
COMMIT;
