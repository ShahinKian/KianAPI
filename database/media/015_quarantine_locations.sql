SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaQuarantine ADD StorageLocationCode nvarchar(40) NOT NULL CONSTRAINT DF_MediaQuarantine_Location DEFAULT 'primary';
GO
ALTER TABLE dbo.MediaQuarantine ADD CONSTRAINT FK_MediaQuarantine_Location FOREIGN KEY(StorageLocationCode) REFERENCES dbo.MediaStorageLocation(Code);
DROP INDEX UX_MediaQuarantine_Held ON dbo.MediaQuarantine;
CREATE UNIQUE INDEX UX_MediaQuarantine_Held ON dbo.MediaQuarantine(TenantId,StorageLocationCode,ObjectKey) WHERE Status='Held';
COMMIT;
