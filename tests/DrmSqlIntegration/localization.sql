SET XACT_ABORT ON;
DECLARE @tenant uniqueidentifier=NEWID(), @other uniqueidentifier=NEWID();
INSERT dbo.TenantLocalization(TenantId,DefaultCulture,TimeZoneId,Currency,Calendar,UpdatedUtc)
VALUES(@tenant,'de-DE','Europe/Berlin','EUR','Gregorian',SYSDATETIMEOFFSET());
INSERT dbo.TenantLocale(TenantId,Culture) VALUES(@tenant,'de-DE'),(@tenant,'fa-IR');
IF (SELECT COUNT(*) FROM dbo.TenantLocale WHERE TenantId=@tenant)<>2 THROW 51000,'Locale insert failed',1;
BEGIN TRY
 INSERT dbo.TenantLocale(TenantId,Culture) VALUES(@other,'de-DE');
 THROW 51001,'Cross-tenant FK failed',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
DELETE dbo.TenantLocalization WHERE TenantId=@tenant;
IF EXISTS(SELECT 1 FROM dbo.TenantLocale WHERE TenantId=@tenant) THROW 51002,'Cascade failed',1;

-- Same user ID has independent preferences across tenants.
INSERT dbo.UserLocalePreference(TenantId,UserId,Culture,UpdatedUtc)
VALUES(@tenant,1,'de-DE',SYSDATETIMEOFFSET()),(@other,1,'fa-IR',SYSDATETIMEOFFSET());
DECLARE @version binary(8)=(SELECT RowVersion FROM dbo.UserLocalePreference WHERE TenantId=@tenant AND UserId=1);
UPDATE dbo.UserLocalePreference SET Culture='en-US' WHERE TenantId=@tenant AND UserId=1 AND RowVersion=@version;
IF @@ROWCOUNT<>1 THROW 51003,'Locale update failed',1;
UPDATE dbo.UserLocalePreference SET Culture='fr-FR' WHERE TenantId=@tenant AND UserId=1 AND RowVersion=@version;
IF @@ROWCOUNT<>0 THROW 51004,'Stale locale version accepted',1;
IF NOT EXISTS(SELECT 1 FROM dbo.UserLocalePreference WHERE TenantId=@other AND UserId=1 AND Culture='fa-IR')
 THROW 51005,'Other tenant preference changed',1;
INSERT dbo.PlaybackPreference(TenantId,UserId,AudioCulture,SubtitleCulture,SubtitleMode,AudioDescription,UpdatedUtc)
VALUES(@tenant,1,'de-DE','fa-IR','Captions',1,SYSDATETIMEOFFSET()),(@other,1,NULL,NULL,'Off',0,SYSDATETIMEOFFSET());
BEGIN TRY
 UPDATE dbo.PlaybackPreference SET SubtitleMode='Invalid' WHERE TenantId=@tenant AND UserId=1;
 THROW 51006,'Invalid subtitle mode accepted',1;
END TRY
BEGIN CATCH
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Independent locale and playback preference fixtures passed';
