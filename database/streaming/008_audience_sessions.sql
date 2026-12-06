SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LiveAudienceSession(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,ChannelId uniqueidentifier NOT NULL,
 UserId bigint NOT NULL,StartedUtc datetimeoffset NOT NULL,ExpiresUtc datetimeoffset NOT NULL,EndedUtc datetimeoffset NULL,
 RowVersion rowversion NOT NULL,
 FOREIGN KEY(TenantId,ChannelId) REFERENCES dbo.LiveChannel(TenantId,Id),
 CHECK(UserId>0 AND ExpiresUtc>StartedUtc AND (EndedUtc IS NULL OR EndedUtc>=StartedUtc)));
CREATE INDEX IX_LiveAudienceSession_Channel_Active ON dbo.LiveAudienceSession(TenantId,ChannelId,ExpiresUtc) WHERE EndedUtc IS NULL;
CREATE INDEX IX_LiveAudienceSession_User_Active ON dbo.LiveAudienceSession(TenantId,UserId,ExpiresUtc) WHERE EndedUtc IS NULL;
COMMIT;
