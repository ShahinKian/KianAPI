SET NOCOUNT ON;
DECLARE @tenant uniqueidentifier='10000000-0000-0000-0000-000000000001',
 @content uniqueidentifier='20000000-0000-0000-0000-000000000001',
 @package uniqueidentifier='30000000-0000-0000-0000-000000000001',
 @job uniqueidentifier='40000000-0000-0000-0000-000000000001';
-- Disable no constraints; populate any required content fields using defaults from migrations.
INSERT dbo.LibraryContent(Id,TenantId,Title,Description,Kind,Structure,MediaKind,Language,Status,CreatedUtc)
VALUES(@content,@tenant,N'Fixture',N'',N'Program',N'Single',N'Video',N'fa',N'Draft',SYSDATETIMEOFFSET());
INSERT dbo.DrmPackage(Id,TenantId,ContentId,AssetId,ProviderCode,ProviderPackageRef,Scheme,Widevine,PlayReady,FairPlay,Status,CreatedUtc,CreatedBy)
VALUES(@package,@tenant,@content,NEWID(),'fixture','fixture','cenc',1,0,0,'Pending',SYSDATETIMEOFFSET(),1);
INSERT dbo.DrmVerificationJob(Id,TenantId,PackageId,RequestId,PackageVersion,ActorId,Status,Attempts,FetchedArtifacts,TotalArtifacts,CreatedUtc,UpdatedUtc)
SELECT @job,@tenant,@package,NEWID(),RowVersion,1,'Queued',0,0,0,SYSDATETIMEOFFSET(),SYSDATETIMEOFFSET() FROM dbo.DrmPackage WHERE Id=@package;
