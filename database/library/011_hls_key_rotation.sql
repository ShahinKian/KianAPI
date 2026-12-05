SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.HlsKeyVersion ADD ScheduledActivationUtc datetimeoffset NULL, ScheduledBy bigint NULL;
GO
ALTER TABLE dbo.HlsKeyVersion ADD CONSTRAINT CK_HlsKeyVersion_Schedule CHECK(
 (ScheduledActivationUtc IS NULL AND ScheduledBy IS NULL) OR
 (ScheduledActivationUtc IS NOT NULL AND ScheduledBy IS NOT NULL AND ScheduledBy>0 AND Status='Staged'));
CREATE UNIQUE INDEX UX_HlsKeyVersion_Schedule ON dbo.HlsKeyVersion(ScheduledActivationUtc)
 WHERE ScheduledActivationUtc IS NOT NULL AND Status='Staged';
DECLARE @constraint sysname;
SELECT @constraint=name FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.HlsKeyLifecycleAudit')
 AND definition LIKE '%Stage%' AND definition LIKE '%Activate%';
IF @constraint IS NULL THROW 50001,'Lifecycle audit constraint missing',1;
DECLARE @dropSql nvarchar(512);
SET @dropSql=N'ALTER TABLE dbo.HlsKeyLifecycleAudit DROP CONSTRAINT '+QUOTENAME(@constraint);
EXEC sys.sp_executesql @dropSql;
ALTER TABLE dbo.HlsKeyLifecycleAudit ADD CONSTRAINT CK_HlsKeyLifecycleAudit_Action
 CHECK(Action IN ('Stage','Activate','Retire','Revoke','Schedule','CancelSchedule','EmergencyRevoke','AutoActivate','AutoRetire'));
COMMIT;
