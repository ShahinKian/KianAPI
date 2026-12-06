SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveRecording ADD TenantId uniqueidentifier NULL, PublisherLeaseId uniqueidentifier NULL,
GenerationId uniqueidentifier NULL, RetainUntilUtc datetimeoffset NULL, SizeBytes bigint NOT NULL CONSTRAINT DF_LiveRecording_Size DEFAULT 0,
ExportContentId uniqueidentifier NULL;
GO
ALTER TABLE dbo.LiveRecording ADD CONSTRAINT FK_LiveRecording_Publisher FOREIGN KEY(TenantId,ChannelId,PublisherLeaseId) REFERENCES dbo.LivePublisherLease(TenantId,ChannelId,Id);
ALTER TABLE dbo.LiveRecording ADD CONSTRAINT CK_LiveRecording_Archive CHECK(GenerationId IS NULL OR (TenantId IS NOT NULL AND PublisherLeaseId IS NOT NULL AND RetainUntilUtc IS NOT NULL AND SizeBytes>=0));
CREATE UNIQUE INDEX UX_LiveRecording_Generation ON dbo.LiveRecording(GenerationId) WHERE GenerationId IS NOT NULL;
CREATE INDEX IX_LiveRecording_Timeline ON dbo.LiveRecording(TenantId,ChannelId,StartedUtc);
CREATE INDEX IX_LiveRecording_Retention ON dbo.LiveRecording(Status,RetainUntilUtc);
COMMIT;
