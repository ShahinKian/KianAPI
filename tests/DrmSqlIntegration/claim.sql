SET NOCOUNT ON;
DECLARE @now datetimeoffset=SYSDATETIMEOFFSET();
UPDATE dbo.DrmVerificationJob SET Status='Processing',LeaseId=NEWID(),LeaseUntilUtc=DATEADD(minute,2,@now),Attempts=Attempts+1,UpdatedUtc=@now
WHERE Id='40000000-0000-0000-0000-000000000001' AND TenantId='10000000-0000-0000-0000-000000000001'
AND Status IN ('Queued','Processing') AND (NextAttemptUtc IS NULL OR NextAttemptUtc<=@now) AND (LeaseUntilUtc IS NULL OR LeaseUntilUtc<=@now);
DECLARE @count int=@@ROWCOUNT;
SELECT CONCAT('CLAIMED:',@count);
