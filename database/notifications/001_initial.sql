SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.InboxNotification(
TenantId uniqueidentifier NOT NULL,Id uniqueidentifier NOT NULL,RecipientId bigint NOT NULL,SenderId bigint NOT NULL,
Title nvarchar(200) NOT NULL,Body nvarchar(2000) NOT NULL,CreatedUtc datetimeoffset NOT NULL,ReadUtc datetimeoffset NULL,
PRIMARY KEY(TenantId,Id),CHECK(RecipientId>0 AND SenderId>0),CHECK(ReadUtc IS NULL OR ReadUtc>=CreatedUtc));
CREATE INDEX IX_InboxNotification_Recipient ON dbo.InboxNotification(TenantId,RecipientId,CreatedUtc,Id);
COMMIT;
