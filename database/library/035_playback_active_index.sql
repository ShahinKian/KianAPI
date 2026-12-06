SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE INDEX IX_PlaybackSession_Tenant_Active ON dbo.PlaybackSession(TenantId,ExpiresUtc) INCLUDE(UserId) WHERE EndedUtc IS NULL;
COMMIT;
