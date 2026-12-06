SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LiveFailoverEvent(
    Id uniqueidentifier NOT NULL CONSTRAINT PK_LiveFailoverEvent PRIMARY KEY,
    TenantId uniqueidentifier NOT NULL,
    ChannelId uniqueidentifier NOT NULL,
    PublisherLeaseId uniqueidentifier NOT NULL,
    PreviousPublisherLeaseId uniqueidentifier NULL,
    SourceId uniqueidentifier NOT NULL,
    PreviousSourceId uniqueidentifier NULL,
    Kind nvarchar(20) NOT NULL,
    OccurredUtc datetimeoffset NOT NULL,
    CONSTRAINT CK_LiveFailoverEvent_Kind CHECK(Kind IN(N'Initial',N'Reconnect',N'SourceChanged')),
    CONSTRAINT FK_LiveFailoverEvent_Publisher FOREIGN KEY(TenantId,ChannelId,PublisherLeaseId) REFERENCES dbo.LivePublisherLease(TenantId,ChannelId,Id),
    CONSTRAINT FK_LiveFailoverEvent_Previous FOREIGN KEY(TenantId,ChannelId,PreviousPublisherLeaseId) REFERENCES dbo.LivePublisherLease(TenantId,ChannelId,Id)
);
CREATE UNIQUE INDEX UX_LiveFailoverEvent_Publisher ON dbo.LiveFailoverEvent(PublisherLeaseId);
CREATE INDEX IX_LiveFailoverEvent_ChannelTime ON dbo.LiveFailoverEvent(TenantId,ChannelId,OccurredUtc);
COMMIT;
