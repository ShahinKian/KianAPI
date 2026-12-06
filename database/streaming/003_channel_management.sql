SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveChannel ADD RowVersion rowversion NOT NULL;
ALTER TABLE dbo.LiveSource ADD CONSTRAINT AK_LiveSource_Channel_Id UNIQUE(ChannelId,Id);
ALTER TABLE dbo.LiveHealth DROP CONSTRAINT FK_LiveHealth_SourceId;
ALTER TABLE dbo.LiveHealth ADD CONSTRAINT FK_LiveHealth_Channel_Source FOREIGN KEY(ChannelId,SourceId) REFERENCES dbo.LiveSource(ChannelId,Id);
COMMIT;
