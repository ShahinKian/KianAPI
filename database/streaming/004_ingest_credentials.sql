SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveSource ADD RowVersion rowversion NOT NULL;
ALTER TABLE dbo.LiveOutput ADD RowVersion rowversion NOT NULL;
ALTER TABLE dbo.LiveChannel ADD CONSTRAINT AK_LiveChannel_Tenant_Id UNIQUE(TenantId,Id);
CREATE TABLE dbo.LiveIngestCredential(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,ChannelId uniqueidentifier NOT NULL,
 SourceId uniqueidentifier NOT NULL,Digest binary(32) NOT NULL,CreatedUtc datetimeoffset NOT NULL,ExpiresUtc datetimeoffset NOT NULL,
 RevokedUtc datetimeoffset NULL,ActorId bigint NOT NULL,RowVersion rowversion NOT NULL,
 FOREIGN KEY(TenantId,ChannelId) REFERENCES dbo.LiveChannel(TenantId,Id),
 FOREIGN KEY(ChannelId,SourceId) REFERENCES dbo.LiveSource(ChannelId,Id),
 CHECK(ActorId>0 AND ExpiresUtc>CreatedUtc AND (RevokedUtc IS NULL OR RevokedUtc>=CreatedUtc)));
CREATE UNIQUE INDEX UX_LiveIngestCredential_Active ON dbo.LiveIngestCredential(TenantId,ChannelId,SourceId) WHERE RevokedUtc IS NULL;
COMMIT;
