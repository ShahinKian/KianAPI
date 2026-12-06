SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LivePublisherLease ADD CONSTRAINT AK_LivePublisherLease_Tenant_Channel_Id UNIQUE(TenantId,ChannelId,Id);
ALTER TABLE dbo.LiveAudienceSession ADD PublisherLeaseId uniqueidentifier NULL;
ALTER TABLE dbo.LiveAudienceSession ADD CONSTRAINT FK_LiveAudienceSession_Publisher FOREIGN KEY(TenantId,ChannelId,PublisherLeaseId) REFERENCES dbo.LivePublisherLease(TenantId,ChannelId,Id);
CREATE INDEX IX_LiveAudienceSession_Tenant_Active ON dbo.LiveAudienceSession(TenantId,ExpiresUtc) WHERE EndedUtc IS NULL;
COMMIT;
