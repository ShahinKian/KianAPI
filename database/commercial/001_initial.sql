SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.ServicePlan (
 Id uniqueidentifier NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL, Currency nvarchar(3) NOT NULL,
 MonthlyPrice decimal(19,4) NOT NULL CHECK(MonthlyPrice>=0), StorageLimitBytes bigint NOT NULL CHECK(StorageLimitBytes>0),
 CenterLimit int NOT NULL CHECK(CenterLimit>0), ConcurrentSessions int NOT NULL CHECK(ConcurrentSessions>0), Active bit NOT NULL);
CREATE TABLE dbo.TenantSubscription (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, PlanId uniqueidentifier NOT NULL,
 StartsUtc datetimeoffset NOT NULL, EndsUtc datetimeoffset NOT NULL, AgreedPrice decimal(19,4) NOT NULL CHECK(AgreedPrice>=0),
 Currency nvarchar(3) NOT NULL, Status nvarchar(20) NOT NULL, CHECK(EndsUtc>StartsUtc), UNIQUE(TenantId,Id),
 FOREIGN KEY(PlanId) REFERENCES dbo.ServicePlan(Id));
CREATE INDEX IX_TenantSubscription_Period ON dbo.TenantSubscription(TenantId,StartsUtc,EndsUtc);
CREATE TABLE dbo.TenantInvoice (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, SubscriptionId uniqueidentifier NOT NULL,
 Amount decimal(19,4) NOT NULL CHECK(Amount>=0), Currency nvarchar(3) NOT NULL, Status nvarchar(20) NOT NULL,
 IssuedUtc datetimeoffset NOT NULL, DueUtc datetimeoffset NOT NULL, UNIQUE(TenantId,Id), UNIQUE(TenantId,SubscriptionId),
 FOREIGN KEY(TenantId,SubscriptionId) REFERENCES dbo.TenantSubscription(TenantId,Id));
CREATE TABLE dbo.InvoicePayment (
 Id uniqueidentifier NOT NULL PRIMARY KEY, InvoiceId uniqueidentifier NOT NULL, TenantId uniqueidentifier NOT NULL,
 Amount decimal(19,4) NOT NULL CHECK(Amount>0), Currency nvarchar(3) NOT NULL, Reference nvarchar(150) NOT NULL UNIQUE,
 RecordedUtc datetimeoffset NOT NULL, RecordedByUserId bigint NOT NULL,
 FOREIGN KEY(TenantId,InvoiceId) REFERENCES dbo.TenantInvoice(TenantId,Id));
COMMIT;
