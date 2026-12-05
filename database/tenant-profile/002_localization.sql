SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantLocalization(
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, DefaultCulture varchar(64) NOT NULL,
 TimeZoneId nvarchar(100) NOT NULL, Currency varchar(3) NOT NULL, Calendar varchar(20) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT CK_TenantLocalization_Calendar CHECK(Calendar IN ('Gregorian','Persian','Hijri')));
CREATE TABLE dbo.TenantLocale(
 TenantId uniqueidentifier NOT NULL, Culture varchar(64) NOT NULL,
 CONSTRAINT PK_TenantLocale PRIMARY KEY(TenantId,Culture),
 CONSTRAINT FK_TenantLocale_Settings FOREIGN KEY(TenantId) REFERENCES dbo.TenantLocalization(TenantId) ON DELETE CASCADE);
COMMIT;
