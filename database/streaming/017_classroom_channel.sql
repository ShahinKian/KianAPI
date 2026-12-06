SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LiveChannel ADD ClassroomOnly bit NOT NULL CONSTRAINT DF_LiveChannel_ClassroomOnly DEFAULT(0);
GO
ALTER TABLE dbo.LiveChannel ADD CONSTRAINT CK_LiveChannel_ClassroomOnly CHECK(ClassroomOnly=0 OR (AllowAds=0 AND RecordingEnabled=0 AND CatchupEnabled=0));
COMMIT;
