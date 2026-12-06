SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LivePublisherLease ADD EndReason nvarchar(20) NULL;
GO
ALTER TABLE dbo.LivePublisherLease ADD CONSTRAINT CK_LivePublisherLease_EndReason
CHECK(EndReason IS NULL OR (EndedUtc IS NOT NULL AND EndReason IN(N'Expired',N'Released',N'Disconnected')));
COMMIT;
