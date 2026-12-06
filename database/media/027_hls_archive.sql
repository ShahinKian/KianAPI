SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaVariantReplica ADD Purpose nvarchar(20) NOT NULL CONSTRAINT DF_MediaVariantReplica_Purpose DEFAULT 'Replica',
 ArchiveSourceReplicaId uniqueidentifier NULL;
GO
ALTER TABLE dbo.MediaVariantReplica ADD CONSTRAINT CK_MediaVariantReplica_Purpose CHECK (
 (Purpose IN ('Replica','Archive') AND ArchiveSourceReplicaId IS NULL) OR
 (Purpose='Restore' AND ArchiveSourceReplicaId IS NOT NULL));
CREATE INDEX IX_MediaVariantReplica_ArchiveSource ON dbo.MediaVariantReplica(TenantId,ArchiveSourceReplicaId);
COMMIT;
