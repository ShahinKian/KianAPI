SET NOCOUNT ON;
DECLARE @id uniqueidentifier='40000000-0000-0000-0000-000000000001',@tenant uniqueidentifier='10000000-0000-0000-0000-000000000001',
 @package uniqueidentifier='30000000-0000-0000-0000-000000000001',@old binary(8),@lease uniqueidentifier;
SELECT @old=RowVersion,@lease=LeaseId FROM dbo.DrmVerificationJob WHERE Id=@id AND Status='Processing' AND Attempts=1;
IF @old IS NULL OR @lease IS NULL THROW 51000,'Expected exactly one claim',1;
-- An expired lease can be reclaimed, changing the version.
UPDATE dbo.DrmVerificationJob SET LeaseUntilUtc=DATEADD(second,-1,SYSDATETIMEOFFSET()) WHERE Id=@id;
UPDATE dbo.DrmVerificationJob SET LeaseId=NEWID(),LeaseUntilUtc=DATEADD(minute,2,SYSDATETIMEOFFSET()),Attempts=Attempts+1 WHERE Id=@id AND LeaseUntilUtc<=SYSDATETIMEOFFSET();
IF @@ROWCOUNT<>1 THROW 51001,'Lease recovery failed',1;
UPDATE dbo.DrmVerificationJob SET FetchedArtifacts=1,TotalArtifacts=1 WHERE Id=@id AND RowVersion=@old;
IF @@ROWCOUNT<>0 THROW 51002,'Stale worker update accepted',1;
SELECT @old=RowVersion FROM dbo.DrmVerificationJob WHERE Id=@id;
UPDATE dbo.DrmVerificationJob SET Status='Cancelled',LeaseId=NULL,LeaseUntilUtc=NULL WHERE Id=@id AND RowVersion=@old;
IF @@ROWCOUNT<>1 THROW 51003,'Cancel failed',1;
UPDATE dbo.DrmVerificationJob SET Status='Completed' WHERE Id=@id AND RowVersion=@old;
IF @@ROWCOUNT<>0 THROW 51004,'Cancelled job completed',1;
-- Cross-tenant package FK must reject a job.
BEGIN TRY
 INSERT dbo.DrmVerificationJob(Id,TenantId,PackageId,RequestId,PackageVersion,ActorId,Status,Attempts,FetchedArtifacts,TotalArtifacts,CreatedUtc,UpdatedUtc)
 VALUES(NEWID(),NEWID(),@package,NEWID(),@old,1,'Queued',0,0,0,SYSDATETIMEOFFSET(),SYSDATETIMEOFFSET());
 THROW 51005,'Cross tenant accepted',1;
END TRY BEGIN CATCH IF ERROR_NUMBER()<>547 THROW; END CATCH;
-- Incomplete structural evidence cannot be persisted.
BEGIN TRY
 UPDATE dbo.DrmPackage SET StructuralVersion=1 WHERE Id=@package;
 THROW 51006,'Incomplete evidence accepted',1;
END TRY BEGIN CATCH IF ERROR_NUMBER()<>547 THROW; END CATCH;
SELECT 'DRM SQL concurrency fixtures passed';
