SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PromotionCoupon(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,RuleId uniqueidentifier NOT NULL,
 Code varchar(40) NOT NULL,MaxUses int NOT NULL,UsedCount int NOT NULL,Enabled bit NOT NULL,
 StartsUtc datetimeoffset NOT NULL,EndsUtc datetimeoffset NOT NULL,RecordedUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,
 RowVersion rowversion NOT NULL,UNIQUE(TenantId,Id),UNIQUE(TenantId,Code),
 FOREIGN KEY(TenantId,RuleId) REFERENCES dbo.ChargeRule(TenantId,Id),
 CHECK(MaxUses BETWEEN 1 AND 1000000 AND UsedCount BETWEEN 0 AND MaxUses AND EndsUtc>StartsUtc AND ActorId>0));
CREATE TABLE dbo.CouponRedemption(
 TenantId uniqueidentifier NOT NULL,InvoiceId uniqueidentifier NOT NULL,CouponId uniqueidentifier NOT NULL,
 ActorId bigint NOT NULL,RecordedUtc datetimeoffset NOT NULL,
 PRIMARY KEY(TenantId,InvoiceId),FOREIGN KEY(TenantId,InvoiceId) REFERENCES dbo.TenantInvoice(TenantId,Id),
 FOREIGN KEY(TenantId,CouponId) REFERENCES dbo.PromotionCoupon(TenantId,Id),CHECK(ActorId>0));
CREATE INDEX IX_CouponRedemption_History ON dbo.CouponRedemption(TenantId,CouponId,RecordedUtc);
COMMIT;
