SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaMultipartUpload ADD ServerSourceSha256 varchar(64) NULL;
GO
ALTER TABLE dbo.MediaMultipartUpload ADD CONSTRAINT CK_MediaMultipartUpload_ServerDigest CHECK(
ServerSourceSha256 IS NULL OR (LEN(ServerSourceSha256)=64 AND ServerSourceSha256 COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9a-f]%' AND CreatedBy=0));
COMMIT;
