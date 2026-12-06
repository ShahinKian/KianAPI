SET XACT_ABORT OFF;
DECLARE @t uniqueidentifier=NEWID(),@center uniqueidentifier=NEWID(),@a uniqueidentifier=NEWID(),@b uniqueidentifier=NEWID(),@s uniqueidentifier=NEWID();
INSERT dbo.LiveChannel(Id,TenantId,CenterId,Title,Description,MediaKind,TimeZoneId,PosterKey,Status,Enabled,AllowAds,DvrSeconds,RecordingEnabled,CatchupEnabled)
VALUES(@a,@t,@center,N'A',N'',N'Audio',N'UTC',N'',N'Offline',1,0,0,0,0),(@b,NEWID(),@center,N'B',N'',N'Audio',N'UTC',N'',N'Offline',1,0,0,0,0);
INSERT dbo.LiveSource(Id,ChannelId,Protocol,EndpointRef,SecretRef,Priority,Enabled) VALUES(@s,@a,N'RTMP',N'fixture',N'',0,1);
BEGIN TRY
 INSERT dbo.LiveHealth VALUES(NEWID(),@b,@s,SYSDATETIMEOFFSET(),1,100,10,0);
 THROW 51000,'Cross-channel health reference accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
DECLARE @version binary(8)=(SELECT RowVersion FROM dbo.LiveChannel WHERE Id=@a);
UPDATE dbo.LiveChannel SET Title=N'Updated' WHERE Id=@a AND RowVersion=@version;
IF @@ROWCOUNT<>1 THROW 51001,'Expected channel update',1;
UPDATE dbo.LiveChannel SET Title=N'Stale' WHERE Id=@a AND RowVersion=@version;
IF @@ROWCOUNT<>0 THROW 51002,'Stale channel update accepted',1;
