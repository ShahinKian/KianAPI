SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LibraryContent ADD ClassroomPrivate bit NOT NULL CONSTRAINT DF_LibraryContent_ClassroomPrivate DEFAULT(0);
GO
ALTER TABLE dbo.LibraryContent ADD CONSTRAINT CK_LibraryContent_ClassroomPrivate CHECK(ClassroomPrivate=0 OR Status IN('Draft','Archived'));
COMMIT;
