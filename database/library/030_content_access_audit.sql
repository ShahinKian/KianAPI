SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ContentAccessAudit(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,ContentId uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL,UserId bigint NULL,Action varchar(20) NOT NULL,
 BeforeMode varchar(20) NULL,AfterMode varchar(20) NULL,
 BeforeStartsUtc datetimeoffset NULL,BeforeEndsUtc datetimeoffset NULL,
 AfterStartsUtc datetimeoffset NULL,AfterEndsUtc datetimeoffset NULL,CreatedUtc datetimeoffset NOT NULL,
 FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.ContentRights(TenantId,ContentId),
 CHECK(ActorId>0 AND (UserId IS NULL OR UserId>0)),
 CHECK(Action COLLATE Latin1_General_100_BIN2 IN ('Policy','Grant','Update','Revoke')),
 CHECK(BeforeMode IS NULL OR BeforeMode COLLATE Latin1_General_100_BIN2 IN ('Free','GrantRequired')),
 CHECK(AfterMode IS NULL OR AfterMode COLLATE Latin1_General_100_BIN2 IN ('Free','GrantRequired')),
 CHECK((BeforeStartsUtc IS NULL AND BeforeEndsUtc IS NULL) OR (BeforeStartsUtc IS NOT NULL AND BeforeEndsUtc>BeforeStartsUtc)),
 CHECK((AfterStartsUtc IS NULL AND AfterEndsUtc IS NULL) OR (AfterStartsUtc IS NOT NULL AND AfterEndsUtc>AfterStartsUtc)));
CREATE INDEX IX_ContentAccessAudit_Content ON dbo.ContentAccessAudit(TenantId,ContentId,CreatedUtc,Id);
COMMIT;
