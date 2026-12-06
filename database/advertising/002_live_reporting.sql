SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE INDEX IX_AdDelivery_LiveReport ON dbo.AdDelivery(TenantId,CenterId,Placement,CreatedUtc) INCLUDE(CampaignId,UserId);
CREATE INDEX IX_AdDelivery_LiveCooldown ON dbo.AdDelivery(TenantId,CenterId,UserId,Placement,CreatedUtc);
COMMIT;
