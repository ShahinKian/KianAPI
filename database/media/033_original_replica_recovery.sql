SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaRelocation ADD RecoveryReplicaId uniqueidentifier NULL;
CREATE INDEX IX_MediaRelocation_RecoveryReplica ON dbo.MediaRelocation(TenantId,RecoveryReplicaId);
COMMIT;
