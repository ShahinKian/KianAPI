SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveIngestCredential ADD CONSTRAINT AK_LiveIngestCredential_Scope_Id UNIQUE(TenantId,ChannelId,SourceId,Id);
CREATE TABLE dbo.LivePublisherLease(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,ChannelId uniqueidentifier NOT NULL,
 SourceId uniqueidentifier NOT NULL,CredentialId uniqueidentifier NOT NULL,EngineActorId bigint NOT NULL,
 StartedUtc datetimeoffset NOT NULL,ExpiresUtc datetimeoffset NOT NULL,EndedUtc datetimeoffset NULL,RowVersion rowversion NOT NULL,
 FOREIGN KEY(TenantId,ChannelId) REFERENCES dbo.LiveChannel(TenantId,Id),
 FOREIGN KEY(ChannelId,SourceId) REFERENCES dbo.LiveSource(ChannelId,Id),
 FOREIGN KEY(TenantId,ChannelId,SourceId,CredentialId) REFERENCES dbo.LiveIngestCredential(TenantId,ChannelId,SourceId,Id),
 CHECK(EngineActorId>0 AND ExpiresUtc>StartedUtc AND (EndedUtc IS NULL OR EndedUtc>=StartedUtc)));
CREATE UNIQUE INDEX UX_LivePublisherLease_Open ON dbo.LivePublisherLease(TenantId,ChannelId) WHERE EndedUtc IS NULL;
COMMIT;
