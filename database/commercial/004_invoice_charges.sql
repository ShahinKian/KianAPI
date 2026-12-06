SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ChargeRule(
 Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL,PlanId uniqueidentifier NOT NULL,
 Country varchar(2) NULL,Currency varchar(3) NOT NULL,DiscountKind varchar(10) NOT NULL,
 DiscountValue decimal(19,4) NOT NULL,TaxPercent decimal(7,4) NOT NULL,StartsUtc datetimeoffset NOT NULL,
 EndsUtc datetimeoffset NULL,RecordedUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,
 UNIQUE(TenantId,Id),FOREIGN KEY(PlanId) REFERENCES dbo.ServicePlan(Id),
 CHECK(ActorId>0 AND TaxPercent BETWEEN 0 AND 100 AND (EndsUtc IS NULL OR EndsUtc>StartsUtc)),
 CHECK((DiscountKind='None' AND DiscountValue=0) OR (DiscountKind='Percent' AND DiscountValue BETWEEN 0 AND 100) OR (DiscountKind='Fixed' AND DiscountValue>=0)));
CREATE INDEX IX_ChargeRule_Tenant_Plan_Start ON dbo.ChargeRule(TenantId,PlanId,StartsUtc);
CREATE TABLE dbo.InvoiceCharge(
 TenantId uniqueidentifier NOT NULL,InvoiceId uniqueidentifier NOT NULL,RuleId uniqueidentifier NULL,
 Currency varchar(3) NOT NULL,Subtotal decimal(19,4) NOT NULL,Discount decimal(19,4) NOT NULL,
 Tax decimal(19,4) NOT NULL,Total decimal(19,4) NOT NULL,TaxPercent decimal(7,4) NOT NULL,
 DiscountKind varchar(10) NOT NULL,DiscountValue decimal(19,4) NOT NULL,
 PRIMARY KEY(TenantId,InvoiceId),FOREIGN KEY(TenantId,InvoiceId) REFERENCES dbo.TenantInvoice(TenantId,Id),
 FOREIGN KEY(TenantId,RuleId) REFERENCES dbo.ChargeRule(TenantId,Id),
 CHECK(Subtotal>=0 AND Discount>=0 AND Discount<=Subtotal AND Tax>=0 AND Total=Subtotal-Discount+Tax AND TaxPercent BETWEEN 0 AND 100),
 CHECK((DiscountKind='None' AND DiscountValue=0) OR (DiscountKind='Percent' AND DiscountValue BETWEEN 0 AND 100) OR (DiscountKind='Fixed' AND DiscountValue>=0)));
COMMIT;
