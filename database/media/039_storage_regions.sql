SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaStorageLocation ADD Country varchar(2) NULL;
GO
ALTER TABLE dbo.MediaStorageLocation ADD CONSTRAINT CK_MediaStorageLocation_Country CHECK(Country IS NULL OR (LEN(Country)=2 AND Country COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'));
CREATE TABLE dbo.TenantStorageRegion(
 TenantId uniqueidentifier NOT NULL PRIMARY KEY,Country varchar(2) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,RowVersion rowversion NOT NULL,
 CHECK(ActorId>0 AND LEN(Country)=2 AND Country COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'));
COMMIT;
