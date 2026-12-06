SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD CreditedPlaybackSeconds bigint NOT NULL CONSTRAINT DF_PlaybackSession_CreditedPlaybackSeconds DEFAULT 0, PositionUpdatedUtc datetimeoffset NULL;
GO
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_CreditedPlaybackSeconds CHECK(CreditedPlaybackSeconds>=0);
COMMIT;
