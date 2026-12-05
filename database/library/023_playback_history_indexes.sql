SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE INDEX IX_PlaybackSession_History ON dbo.PlaybackSession(TenantId,CenterId,UserId,LastSeenUtc,Id);
CREATE INDEX IX_PlaybackSession_Resume ON dbo.PlaybackSession(TenantId,CenterId,UserId,ContentId,AssetId,LastSeenUtc,Id);
COMMIT;
