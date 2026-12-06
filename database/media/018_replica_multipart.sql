SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaReplica ADD MultipartUploadId nvarchar(1024) NULL,
 CompletedParts int NOT NULL CONSTRAINT DF_MediaReplica_CompletedParts DEFAULT 0;
GO
ALTER TABLE dbo.MediaReplica ADD CONSTRAINT CK_MediaReplica_CompletedParts CHECK(CompletedParts BETWEEN 0 AND 640);
COMMIT;
