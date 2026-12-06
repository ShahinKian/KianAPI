SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentAccessPolicy(
 TenantId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,Mode varchar(20) NOT NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,ContentId),FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.ContentRights(TenantId,ContentId),
 CHECK(Mode COLLATE Latin1_General_100_BIN2 IN ('Free','GrantRequired')));
CREATE TABLE dbo.ContentAccessGrant(
 TenantId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,UserId bigint NOT NULL,
 StartsUtc datetimeoffset NOT NULL,EndsUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,ContentId,UserId),FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.ContentAccessPolicy(TenantId,ContentId),
 CHECK(UserId>0 AND ActorId>0 AND EndsUtc>StartsUtc));
COMMIT;
