SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LearningOffer(
TenantId uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,Currency nvarchar(3) NOT NULL,
Amount decimal(19,4) NOT NULL CHECK(Amount>=0),AccessDays int NOT NULL CHECK(AccessDays BETWEEN 1 AND 366),
Enabled bit NOT NULL,RowVersion rowversion NOT NULL,PRIMARY KEY(TenantId,CourseId,Currency),
FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id));
CREATE TABLE dbo.LearningOrder(
TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,CourseId uniqueidentifier NOT NULL,UserId bigint NOT NULL CHECK(UserId>0),
Currency nvarchar(3) NOT NULL,Amount decimal(19,4) NOT NULL CHECK(Amount>=0),AccessDays int NOT NULL CHECK(AccessDays BETWEEN 1 AND 366),
Status nvarchar(20) NOT NULL CHECK(Status IN('Pending','Fulfilled','Cancelled')),
CreatedUtc datetimeoffset NOT NULL,ExpiresUtc datetimeoffset NOT NULL,FulfilledUtc datetimeoffset NULL,
ConfirmedBy bigint NULL,PaymentReference nvarchar(150) NULL,
PRIMARY KEY(TenantId,Id),FOREIGN KEY(TenantId,CourseId) REFERENCES dbo.LearningCourse(TenantId,Id),
CONSTRAINT CK_LearningOrder_Expiry CHECK(ExpiresUtc>CreatedUtc),
CONSTRAINT CK_LearningOrder_Fulfillment CHECK((Status='Fulfilled' AND FulfilledUtc IS NOT NULL AND
((Amount=0 AND PaymentReference IS NULL AND ConfirmedBy IS NULL) OR
(Amount>0 AND PaymentReference IS NOT NULL AND ConfirmedBy IS NOT NULL AND ConfirmedBy>0 AND ConfirmedBy<>UserId)))
OR (Status<>'Fulfilled' AND FulfilledUtc IS NULL AND PaymentReference IS NULL AND ConfirmedBy IS NULL)));
CREATE UNIQUE INDEX UX_LearningOrder_PaymentReference ON dbo.LearningOrder(PaymentReference) WHERE PaymentReference IS NOT NULL;
CREATE INDEX IX_LearningOrder_Buyer ON dbo.LearningOrder(TenantId,UserId,CreatedUtc);
COMMIT;
