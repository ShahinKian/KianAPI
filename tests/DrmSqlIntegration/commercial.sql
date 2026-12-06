DECLARE @plan uniqueidentifier=NEWID(), @now datetimeoffset=SYSDATETIMEOFFSET();
INSERT dbo.ServicePlan VALUES(@plan,N'fixture',N'EUR',10,1000,1,1,1);
INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'DE','EUR',10.25,@now,NULL);
INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'JP','JPY',1200,@now,NULL);
BEGIN TRY
 INSERT dbo.RegionalPlanPrice VALUES(NEWID(),@plan,'DE','EUR',20,@now,NULL);
 THROW 51000,'Duplicate regional price accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
PRINT 'Regional price fixtures passed';

DECLARE @tenant uniqueidentifier=NEWID(), @subscription uniqueidentifier=NEWID(), @invoice uniqueidentifier=NEWID();
INSERT dbo.TenantSubscription VALUES(@subscription,@tenant,@plan,@now,DATEADD(month,2,@now),20,N'EUR',N'Active');
INSERT dbo.TenantInvoice VALUES(@invoice,@tenant,@subscription,20,N'EUR',N'Issued',@now,@now);
INSERT dbo.InvoicePriceSnapshot VALUES(@tenant,@invoice,@plan,NULL,NULL,'EUR',10,2,20,@now,1);
BEGIN TRY
 INSERT dbo.InvoicePriceSnapshot VALUES(NEWID(),@invoice,@plan,NULL,NULL,'EUR',10,2,20,@now,1);
 THROW 51001,'Cross tenant snapshot accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
INSERT dbo.ExchangeRate VALUES(NEWID(),'EUR','USD',1.123456789012,N'fixture',@now,@now,1);
BEGIN TRY
 INSERT dbo.ExchangeRate VALUES(NEWID(),'EUR','EUR',1,N'fixture',@now,@now,1);
 THROW 51002,'Invalid currency pair accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Financial snapshot and exchange rate fixtures passed';

DECLARE @rule uniqueidentifier=NEWID();
INSERT dbo.ChargeRule VALUES(@rule,@tenant,@plan,NULL,'EUR','Percent',10,11.1111,@now,NULL,@now,1);
INSERT dbo.InvoiceCharge VALUES(@tenant,@invoice,@rule,'EUR',20,2,2,20,11.1111,'Percent',10);
BEGIN TRY
 UPDATE dbo.InvoiceCharge SET Total=21 WHERE TenantId=@tenant AND InvoiceId=@invoice;
 THROW 51003,'Invalid charge total accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Invoice charge constraints passed';

DECLARE @coupon uniqueidentifier=NEWID();
INSERT dbo.PromotionCoupon(Id,TenantId,RuleId,Code,MaxUses,UsedCount,Enabled,StartsUtc,EndsUtc,RecordedUtc,ActorId)
VALUES(@coupon,@tenant,@rule,'FIXTURE',1,1,1,@now,DATEADD(day,1,@now),@now,1);
INSERT dbo.CouponRedemption VALUES(@tenant,@invoice,@coupon,1,@now);
BEGIN TRY
 UPDATE dbo.PromotionCoupon SET UsedCount=2 WHERE Id=@coupon;
 THROW 51004,'Coupon cap bypassed',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
BEGIN TRY
 INSERT dbo.CouponRedemption VALUES(@tenant,@invoice,@coupon,1,@now);
 THROW 51005,'Duplicate redemption accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
PRINT 'Coupon constraints passed';

INSERT dbo.TenantMarket(TenantId,Country,Currency,Enabled,AllowBasePrice,Reference,ActorId,UpdatedUtc)
VALUES(@tenant,'DE','EUR',1,1,N'fixture',1,@now);
BEGIN TRY
 INSERT dbo.TenantMarket(TenantId,Country,Currency,Enabled,AllowBasePrice,Reference,ActorId,UpdatedUtc)
 VALUES(@tenant,'DE','EUR',1,0,N'duplicate',1,@now);
 THROW 51006,'Duplicate market accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
PRINT 'Tenant market constraints passed';

DECLARE @intent uniqueidentifier=NEWID();
INSERT dbo.PaymentIntent(TenantId,Id,InvoiceId,Provider,Currency,Amount,Status,CreatedUtc,ExpiresUtc,ActorId)
VALUES(@tenant,@intent,@invoice,'Unassigned','EUR',20,'Pending',@now,DATEADD(minute,30,@now),1);
BEGIN TRY
 INSERT dbo.PaymentIntent(TenantId,Id,InvoiceId,Provider,Currency,Amount,Status,CreatedUtc,ExpiresUtc,ActorId)
 VALUES(@tenant,NEWID(),@invoice,'Unassigned','EUR',20,'Pending',@now,DATEADD(minute,30,@now),1);
 THROW 51007,'Duplicate pending intent accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
UPDATE dbo.PaymentIntent SET Status='Cancelled',CancelledUtc=@now,CancelledBy=1 WHERE TenantId=@tenant AND Id=@intent;
INSERT dbo.PaymentIntent(TenantId,Id,InvoiceId,Provider,Currency,Amount,Status,CreatedUtc,ExpiresUtc,ActorId)
VALUES(@tenant,NEWID(),@invoice,'Unassigned','EUR',20,'Pending',@now,DATEADD(minute,30,@now),1);
IF EXISTS(SELECT 1 FROM dbo.TenantInvoice WHERE Id=@invoice AND Status<>'Issued') THROW 51008,'Unexpected settlement',1;
PRINT 'Payment intent constraints passed';

DECLARE @foreignTenant uniqueidentifier=NEWID();
BEGIN TRY
 INSERT dbo.PaymentIntent(TenantId,Id,InvoiceId,Provider,Currency,Amount,Status,CreatedUtc,ExpiresUtc,ActorId)
 VALUES(@foreignTenant,NEWID(),@invoice,'Unassigned','EUR',20,'Pending',@now,DATEADD(minute,30,@now),1);
 THROW 51009,'Cross tenant intent accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
BEGIN TRY
 INSERT dbo.PromotionCoupon(Id,TenantId,RuleId,Code,MaxUses,UsedCount,Enabled,StartsUtc,EndsUtc,RecordedUtc,ActorId)
 VALUES(NEWID(),@foreignTenant,@rule,'FOREIGN',1,0,1,@now,DATEADD(day,1,@now),@now,1);
 THROW 51010,'Cross tenant coupon rule accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
-- Different tenants may use the same market pair.
INSERT dbo.TenantMarket(TenantId,Country,Currency,Enabled,AllowBasePrice,Reference,ActorId,UpdatedUtc)
VALUES(@foreignTenant,'DE','EUR',0,0,N'fixture',1,@now);
IF (SELECT COUNT(*) FROM dbo.TenantMarket WHERE Country='DE' AND Currency='EUR')<>2
 THROW 51011,'Tenant market isolation failed',1;
PRINT 'Cross tenant commerce fixtures passed';
