SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LivePublisherLease ADD ConnectionId uniqueidentifier NULL;
COMMIT;
