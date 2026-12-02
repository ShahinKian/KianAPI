SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentRights (
 TenantId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL,
 RightsHolder nvarchar(200) NOT NULL, LicenseReference nvarchar(300) NOT NULL,
 ValidFromUtc datetimeoffset NOT NULL, ValidUntilUtc datetimeoffset NULL,
 AllowOnDemand bit NOT NULL, AllowLinear bit NOT NULL, AllowAdvertising bit NOT NULL,
 PRIMARY KEY(TenantId,ContentId),
 CHECK(ValidUntilUtc IS NULL OR ValidUntilUtc>ValidFromUtc),
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
COMMIT;
