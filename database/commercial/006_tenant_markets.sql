SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantMarket(
 TenantId uniqueidentifier NOT NULL,Country varchar(2) NOT NULL,Currency varchar(3) NOT NULL,
 Enabled bit NOT NULL,AllowBasePrice bit NOT NULL,Reference nvarchar(150) NOT NULL,
 ActorId bigint NOT NULL,UpdatedUtc datetimeoffset NOT NULL,RowVersion rowversion NOT NULL,
 CONSTRAINT PK_TenantMarket PRIMARY KEY(TenantId,Country,Currency),
 CONSTRAINT CK_TenantMarket_Actor CHECK(ActorId>0));
COMMIT;
