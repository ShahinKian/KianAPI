SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PaymentIntent(
 TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,InvoiceId uniqueidentifier NOT NULL,
 Provider varchar(40) NOT NULL,Currency varchar(3) NOT NULL,Amount decimal(19,4) NOT NULL,Status varchar(20) NOT NULL,
 CreatedUtc datetimeoffset NOT NULL,ExpiresUtc datetimeoffset NOT NULL,ActorId bigint NOT NULL,
 CancelledUtc datetimeoffset NULL,CancelledBy bigint NULL,RowVersion rowversion NOT NULL,
 PRIMARY KEY(TenantId,Id),FOREIGN KEY(TenantId,InvoiceId) REFERENCES dbo.TenantInvoice(TenantId,Id),
 CHECK(Amount>0 AND ActorId>0 AND ExpiresUtc>CreatedUtc),
 CHECK((Status='Pending' AND CancelledUtc IS NULL AND CancelledBy IS NULL) OR
 (Status='Cancelled' AND CancelledUtc IS NOT NULL AND CancelledBy IS NOT NULL AND CancelledBy>0 AND CancelledUtc>=CreatedUtc)));
CREATE UNIQUE INDEX UX_PaymentIntent_Pending ON dbo.PaymentIntent(TenantId,InvoiceId) WHERE Status='Pending';
COMMIT;
