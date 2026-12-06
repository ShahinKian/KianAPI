SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaColdTransition ADD
 ColdObjects int NOT NULL CONSTRAINT DF_MediaColdTransition_ColdObjects DEFAULT 0,
 ObservationStatus nvarchar(20) NOT NULL CONSTRAINT DF_MediaColdTransition_ObservationStatus DEFAULT 'Pending',
 LastObservedUtc datetimeoffset NULL, ColdConfirmedUtc datetimeoffset NULL,
 NextObservationUtc datetimeoffset NULL, ObservationError nvarchar(100) NULL;
GO
ALTER TABLE dbo.MediaColdTransition ADD CONSTRAINT CK_MediaColdTransition_ObservationStatus CHECK(ObservationStatus IN ('Pending','Partial','Confirmed','Mismatch','Missing','Error','Overdue'));
ALTER TABLE dbo.MediaColdTransition ADD CONSTRAINT CK_MediaColdTransition_ColdObjects CHECK(ColdObjects BETWEEN 0 AND ObjectCount);
CREATE INDEX IX_MediaColdTransition_Observation ON dbo.MediaColdTransition(Status,NextObservationUtc);
COMMIT;
