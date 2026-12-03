SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaReplicaDisposal (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL,
 ReplicaId uniqueidentifier NOT NULL, Kind nvarchar(20) NOT NULL CHECK(Kind IN ('Original','HLS')),
 LocationCode nvarchar(40) NOT NULL, ObjectPrefix nvarchar(500) NOT NULL, SizeBytes bigint NOT NULL CHECK(SizeBytes>0),
 Status nvarchar(20) NOT NULL CHECK(Status IN ('Held','Released','Deleted')),
 DeletionStarted bit NOT NULL DEFAULT 0, CreatedUtc datetimeoffset NOT NULL, EligibleUtc datetimeoffset NOT NULL,
 CreatedBy bigint NOT NULL, ResolvedUtc datetimeoffset NULL, ResolvedBy bigint NULL, RowVersion rowversion NOT NULL);
CREATE UNIQUE INDEX UX_MediaReplicaDisposal_Held ON dbo.MediaReplicaDisposal(TenantId,Kind,ReplicaId) WHERE Status='Held';
CREATE INDEX IX_MediaReplicaDisposal_State ON dbo.MediaReplicaDisposal(TenantId,Status,EligibleUtc);
COMMIT;
