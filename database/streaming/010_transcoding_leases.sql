SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.LiveTranscodingLease(
 Id uniqueidentifier NOT NULL PRIMARY KEY,
 TenantId uniqueidentifier NOT NULL,
 ChannelId uniqueidentifier NOT NULL,
 PublisherLeaseId uniqueidentifier NOT NULL,
 WorkerId uniqueidentifier NOT NULL,
 Units int NOT NULL CHECK(Units BETWEEN 1 AND 64),
 StartedUtc datetimeoffset NOT NULL,
 ExpiresUtc datetimeoffset NOT NULL,
 EndedUtc datetimeoffset NULL,
 RowVersion rowversion NOT NULL,
 CONSTRAINT CK_LiveTranscodingLease_Deadline CHECK(ExpiresUtc>StartedUtc),
 CONSTRAINT FK_LiveTranscodingLease_Publisher FOREIGN KEY(TenantId,ChannelId,PublisherLeaseId)
 REFERENCES dbo.LivePublisherLease(TenantId,ChannelId,Id)
);
CREATE UNIQUE INDEX UX_LiveTranscodingLease_Open ON dbo.LiveTranscodingLease(PublisherLeaseId) WHERE EndedUtc IS NULL;
CREATE INDEX IX_LiveTranscodingLease_Tenant ON dbo.LiveTranscodingLease(TenantId,ExpiresUtc) WHERE EndedUtc IS NULL;
COMMIT;
