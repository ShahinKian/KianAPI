SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.RegionalPlanPrice(
 Id uniqueidentifier NOT NULL PRIMARY KEY, PlanId uniqueidentifier NOT NULL,
 Country varchar(2) NOT NULL, Currency varchar(3) NOT NULL, MonthlyPrice decimal(19,4) NOT NULL,
 StartsUtc datetimeoffset NOT NULL, EndsUtc datetimeoffset NULL,
 CONSTRAINT FK_RegionalPlanPrice_Plan FOREIGN KEY(PlanId) REFERENCES dbo.ServicePlan(Id),
 CONSTRAINT CK_RegionalPlanPrice_Amount CHECK(MonthlyPrice>=0),
 CONSTRAINT CK_RegionalPlanPrice_Period CHECK(EndsUtc IS NULL OR EndsUtc>StartsUtc),
 CONSTRAINT UQ_RegionalPlanPrice_Start UNIQUE(PlanId,Country,Currency,StartsUtc));
COMMIT;
