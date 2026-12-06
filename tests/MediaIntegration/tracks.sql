-- Test the actual post-migration schema, with isolated synthetic rows.
DECLARE @tenant uniqueidentifier=NEWID(), @asset uniqueidentifier=NEWID(), @variant uniqueidentifier=NEWID(), @other uniqueidentifier=NEWID();
INSERT dbo.MediaAsset(Id,TenantId,ContentId,Name,ContentType,SizeBytes,Status,StorageKey,CreatedUtc)
VALUES(@asset,@tenant,NEWID(),N'fixture',N'video/mp4',100,N'Ready',N'fixture',SYSDATETIMEOFFSET());
INSERT dbo.MediaVariant(Id,TenantId,AssetId,Format,ObjectPrefix,ManifestName,SizeBytes,CreatedUtc)
VALUES(@variant,@tenant,@asset,N'HLS',N'fixture',N'master.m3u8',100,SYSDATETIMEOFFSET());
INSERT dbo.MediaCaption(Id,TenantId,AssetId,Language,Label,WebVtt,SizeBytes,CreatedUtc)
VALUES(NEWID(),@tenant,@asset,N'en',N'English',N'WEBVTT',6,SYSDATETIMEOFFSET());
INSERT dbo.MediaCaption(Id,TenantId,AssetId,Language,Label,WebVtt,SizeBytes,CreatedUtc,Kind)
VALUES(NEWID(),@tenant,@asset,N'en',N'English SDH',N'WEBVTT',6,SYSDATETIMEOFFSET(),'Captions');
IF (SELECT COUNT(*) FROM dbo.MediaCaption WHERE TenantId=@tenant AND AssetId=@asset)<>2 THROW 51000,'Caption kinds failed',1;
INSERT dbo.MediaVariantTrack VALUES(@tenant,@asset,@variant,'a0',1,'audio','en',1,1,0,0,0,0);
INSERT dbo.MediaVariantTrack VALUES(@tenant,@asset,@variant,'s0',2,'subtitle','de',0,0,0,0,1,0);
BEGIN TRY
 INSERT dbo.MediaVariantTrack VALUES(@other,@asset,@variant,'a1',3,'audio','fa',0,0,1,0,0,0);
 THROW 51001,'Cross tenant track accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
BEGIN TRY
 INSERT dbo.MediaVariantTrack VALUES(@tenant,@asset,@variant,'s1',4,'audio','fa',0,0,1,0,0,0);
 THROW 51002,'Invalid rendition accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
DELETE dbo.MediaVariant WHERE Id=@variant AND TenantId=@tenant;
IF EXISTS(SELECT 1 FROM dbo.MediaVariantTrack WHERE TenantId=@tenant AND VariantId=@variant) THROW 51003,'Track cascade failed',1;
PRINT 'Media caption and rendition SQL fixtures passed';

DECLARE @regionTenant uniqueidentifier=NEWID();
INSERT dbo.TenantStorageRegion(TenantId,Country,UpdatedUtc,ActorId) VALUES(@regionTenant,'DE',SYSDATETIMEOFFSET(),1);
BEGIN TRY
 UPDATE dbo.TenantStorageRegion SET Country='de' WHERE TenantId=@regionTenant;
 THROW 51020,'Invalid country accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Storage region constraints passed';

DECLARE @cdnTenant uniqueidentifier=NEWID();
INSERT dbo.TenantCdnRoute(TenantId,Country,EdgeCode,Priority,Enabled,ActorId,UpdatedUtc) VALUES(@cdnTenant,'DE','edge-de',10,1,1,SYSDATETIMEOFFSET());
BEGIN TRY
 UPDATE dbo.TenantCdnRoute SET Priority=-1 WHERE TenantId=@cdnTenant;
 THROW 51021,'Invalid CDN priority accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'CDN route constraints passed';

INSERT dbo.TenantCdnRoute(TenantId,Country,EdgeCode,Priority,Enabled,ActorId,UpdatedUtc)
VALUES(NEWID(),'DE','edge-de',20,1,1,SYSDATETIMEOFFSET());
BEGIN TRY
 INSERT dbo.TenantCdnRoute(TenantId,Country,EdgeCode,Priority,Enabled,ActorId,UpdatedUtc)
 VALUES(@cdnTenant,'DE','edge-de',20,1,1,SYSDATETIMEOFFSET());
 THROW 51022,'Duplicate tenant CDN route accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
PRINT 'CDN route isolation passed';

DECLARE @captureTenant uniqueidentifier=NEWID(),@captureAsset uniqueidentifier=NEWID();
INSERT dbo.MediaAsset(Id,TenantId,ContentId,Name,ContentType,SizeBytes,Status,StorageKey,CreatedUtc)
VALUES(@captureAsset,@captureTenant,NEWID(),N'capture',N'video/mp4',33554432,N'Pending',N'fixture',SYSDATETIMEOFFSET());
INSERT dbo.MediaMultipartUpload(TenantId,AssetId,UploadId,PartSizeBytes,ExpiresUtc,CreatedBy,ServerSourceSha256)
VALUES(@captureTenant,@captureAsset,N'',16777216,DATEADD(day,1,SYSDATETIMEOFFSET()),0,REPLICATE('a',64));
BEGIN TRY
 UPDATE dbo.MediaMultipartUpload SET ServerSourceSha256=REPLICATE('z',64) WHERE AssetId=@captureAsset;
 THROW 51023,'Invalid server digest accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Durable capture journal constraints passed';

BEGIN TRY
 UPDATE dbo.MediaMultipartUpload SET RecoveryAttempts=9 WHERE AssetId=@captureAsset;
 THROW 51024,'Unbounded recovery accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Capture recovery attempts constrained';

IF NOT EXISTS(SELECT 1 FROM dbo.MediaMultipartUpload WHERE AssetId=@captureAsset AND ServerSourceSha256 IS NOT NULL AND CreatedBy=0) THROW 51025,'Server journal lost',1;
PRINT 'Server journal retained for explicit cleanup';
