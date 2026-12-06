SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaReplica ADD ColdRestoreId uniqueidentifier NULL;
GO
CREATE INDEX IX_MediaReplica_ColdRestore ON dbo.MediaReplica(TenantId,ColdRestoreId);
COMMIT;
