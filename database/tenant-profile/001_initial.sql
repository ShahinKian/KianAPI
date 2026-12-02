SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantProfile (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY,
 CustomerType nvarchar(20) NOT NULL CHECK(CustomerType IN ('Individual','Organization')),
 LegalName nvarchar(200) NOT NULL, RegistrationNumber nvarchar(100) NOT NULL,
 ContactEmail nvarchar(254) NOT NULL, ContactPhone nvarchar(50) NOT NULL,
 BillingAddress nvarchar(1000) NOT NULL, TimeZoneId nvarchar(100) NOT NULL,
 Locale nvarchar(20) NOT NULL, UpdatedUtc datetimeoffset NOT NULL, UpdatedBy bigint NOT NULL,
 RowVersion rowversion NOT NULL);
COMMIT;
