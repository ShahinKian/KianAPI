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
