SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveTranscodingLease ADD HeartbeatUtc datetimeoffset NULL, EndReason nvarchar(20) NULL;
GO
ALTER TABLE dbo.LiveTranscodingLease ADD CONSTRAINT CK_LiveTranscodingLease_EndReason
CHECK(EndReason IS NULL OR (EndedUtc IS NOT NULL AND EndReason IN (N'Released',N'Completed',N'Failed',N'Cancelled',N'LeaseLost',N'Expired')));
COMMIT;
