SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaStorageLocation ADD IsArchive bit NOT NULL CONSTRAINT DF_MediaStorageLocation_IsArchive DEFAULT 0;
GO
ALTER TABLE dbo.MediaRelocation ADD Purpose nvarchar(20) NOT NULL CONSTRAINT DF_MediaRelocation_Purpose DEFAULT 'Move';
GO
ALTER TABLE dbo.MediaRelocation ADD CONSTRAINT CK_MediaRelocation_Purpose CHECK(Purpose IN ('Move','Archive','Restore'));
COMMIT;
