SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentRegionalRight(
 TenantId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,Country varchar(2) NOT NULL,
 CONSTRAINT PK_ContentRegionalRight PRIMARY KEY(TenantId,ContentId,Country),
 CONSTRAINT FK_ContentRegionalRight_Rights FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.ContentRights(TenantId,ContentId),
 CONSTRAINT CK_ContentRegionalRight_Country CHECK(LEN(Country)=2 AND Country COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'));
COMMIT;
