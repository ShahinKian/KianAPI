-- Isolated SQL constraints: not an HTTP authorization test.
SET NOCOUNT ON;
DECLARE @tenant uniqueidentifier=NEWID(),@other uniqueidentifier=NEWID(),@content uniqueidentifier=NEWID(),
 @session uniqueidentifier=NEWID(),@now datetimeoffset=SYSDATETIMEOFFSET();
INSERT dbo.LibraryContent(Id,TenantId,Title,Description,Kind,Structure,MediaKind,Language,Status,CreatedUtc)
VALUES(@content,@tenant,N'Fixture',N'',N'Program',N'Single',N'Video',N'fa',N'Draft',@now);
INSERT dbo.ContentRights(TenantId,ContentId,RightsHolder,LicenseReference,ValidFromUtc,ValidUntilUtc,AllowOnDemand,AllowLinear,AllowAdvertising)
VALUES(@tenant,@content,N'Fixture',N'Fixture',@now,DATEADD(day,1,@now),1,0,0);
INSERT dbo.ContentRegionalRight VALUES(@tenant,@content,'DE'),(@tenant,@content,'IR');
BEGIN TRY
 INSERT dbo.ContentRegionalRight VALUES(@other,@content,'DE');
 THROW 51030,'Cross tenant regional right accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
BEGIN TRY
 INSERT dbo.ContentRegionalRight VALUES(@tenant,@content,'de');
 THROW 51031,'Noncanonical region accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER() NOT IN (547,2601,2627) THROW;
END CATCH;
INSERT dbo.LibraryContentTranslation(TenantId,ContentId,Culture,Title,Description,SeoTitle,SeoDescription,UpdatedUtc)
VALUES(@tenant,@content,'fa-IR',N'آزمایش',N'',N'',N'',@now),(@tenant,@content,'de-DE',N'Prüfung',N'',N'',N'',@now);
IF NOT EXISTS(SELECT 1 FROM dbo.LibraryContentTranslation WHERE TenantId=@tenant AND ContentId=@content AND Culture='fa-IR' AND Title=N'آزمایش')
 THROW 51032,'Unicode translation failed',1;
BEGIN TRY
 INSERT dbo.LibraryContentTranslation(TenantId,ContentId,Culture,Title,Description,SeoTitle,SeoDescription,UpdatedUtc)
 VALUES(@other,@content,'de-DE',N'Foreign',N'',N'',N'',@now);
 THROW 51033,'Cross tenant translation accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
INSERT dbo.PlaybackSession(Id,TenantId,CenterId,ContentId,UserId,MediaKind,DurationSeconds,PositionSeconds,StartedUtc,LastSeenUtc,ExpiresUtc,RegionalCountry)
VALUES(@session,@tenant,NEWID(),@content,1,N'Video',60,0,@now,@now,DATEADD(minute,2,@now),'DE');
BEGIN TRY
 UPDATE dbo.PlaybackSession SET RegionalCountry='de' WHERE Id=@session;
 THROW 51034,'Invalid pinned country accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Regional rights, Unicode translation and pinned region SQL fixtures passed';
