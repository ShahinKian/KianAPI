SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantCdnRoute(
 TenantId uniqueidentifier NOT NULL,Country varchar(2) NOT NULL,EdgeCode varchar(40) NOT NULL,
 Priority int NOT NULL,Enabled bit NOT NULL,ActorId bigint NOT NULL,UpdatedUtc datetimeoffset NOT NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,Country,EdgeCode),
 CHECK(Priority BETWEEN 0 AND 1000 AND ActorId>0),
 CHECK(LEN(Country)=2 AND Country COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'),
 CHECK(LEN(EdgeCode)>0 AND EdgeCode COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^a-z0-9-]%'));
COMMIT;
