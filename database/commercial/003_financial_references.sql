SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.InvoicePriceSnapshot(
 TenantId uniqueidentifier NOT NULL, InvoiceId uniqueidentifier NOT NULL, PlanId uniqueidentifier NOT NULL,
 RegionalPriceId uniqueidentifier NULL, Country varchar(2) NULL, Currency varchar(3) NOT NULL,
 MonthlyPrice decimal(19,4) NOT NULL, Months int NOT NULL, Total decimal(19,4) NOT NULL,
 RecordedUtc datetimeoffset NOT NULL, ActorId bigint NOT NULL,
 CONSTRAINT PK_InvoicePriceSnapshot PRIMARY KEY(TenantId,InvoiceId),
 CONSTRAINT FK_InvoicePriceSnapshot_Invoice FOREIGN KEY(TenantId,InvoiceId) REFERENCES dbo.TenantInvoice(TenantId,Id),
 CONSTRAINT FK_InvoicePriceSnapshot_Plan FOREIGN KEY(PlanId) REFERENCES dbo.ServicePlan(Id),
 CONSTRAINT FK_InvoicePriceSnapshot_Regional FOREIGN KEY(RegionalPriceId) REFERENCES dbo.RegionalPlanPrice(Id),
 CONSTRAINT CK_InvoicePriceSnapshot_Money CHECK(MonthlyPrice>=0 AND Months BETWEEN 1 AND 36 AND Total=MonthlyPrice*Months AND ActorId>0),
 CONSTRAINT CK_InvoicePriceSnapshot_Country CHECK((RegionalPriceId IS NULL AND Country IS NULL) OR (RegionalPriceId IS NOT NULL AND Country IS NOT NULL)));
CREATE TABLE dbo.ExchangeRate(
 Id uniqueidentifier NOT NULL PRIMARY KEY,BaseCurrency varchar(3) NOT NULL,QuoteCurrency varchar(3) NOT NULL,
 Rate decimal(28,12) NOT NULL,Source nvarchar(100) NOT NULL,EffectiveUtc datetimeoffset NOT NULL,
 RecordedUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,
 CONSTRAINT CK_ExchangeRate_Value CHECK(Rate>0 AND BaseCurrency<>QuoteCurrency AND EffectiveUtc<=RecordedUtc AND ActorId>0),
 CONSTRAINT UQ_ExchangeRate_Source UNIQUE(BaseCurrency,QuoteCurrency,Source,EffectiveUtc));
COMMIT;
