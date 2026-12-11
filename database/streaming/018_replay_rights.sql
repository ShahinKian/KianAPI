SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveRecording ADD ReplayApproved bit NOT NULL CONSTRAINT DF_LiveRecording_ReplayApproved DEFAULT(0),
ReplayUntilUtc datetimeoffset NULL, ReplayReviewedUtc datetimeoffset NULL, ReplayReviewedBy bigint NULL,
ReplayRevision int NOT NULL CONSTRAINT DF_LiveRecording_ReplayRevision DEFAULT(0), ReplayNote nvarchar(500) NULL;
GO
ALTER TABLE dbo.LiveRecording ADD CONSTRAINT CK_LiveRecording_ReplayRights CHECK (
ReplayRevision>=0 AND (ReplayApproved=0 OR (TenantId IS NOT NULL AND GenerationId IS NOT NULL AND
ReplayUntilUtc IS NOT NULL AND ReplayReviewedUtc IS NOT NULL AND ReplayReviewedBy IS NOT NULL AND ReplayReviewedBy>0
AND ReplayUntilUtc>ReplayReviewedUtc AND RetainUntilUtc IS NOT NULL AND ReplayUntilUtc<=RetainUntilUtc
AND ReplayNote IS NOT NULL AND LEN(ReplayNote)>0)));
CREATE INDEX IX_LiveRecording_Replay ON dbo.LiveRecording(TenantId,ChannelId,ReplayUntilUtc) WHERE ReplayApproved=1;
COMMIT;
