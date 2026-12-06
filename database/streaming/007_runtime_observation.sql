SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LivePublisherLease ADD LastReadyUtc datetimeoffset NULL;
COMMIT;
