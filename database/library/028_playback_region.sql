SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.PlaybackSession ADD RegionalCountry varchar(2) NULL;
GO
ALTER TABLE dbo.PlaybackSession ADD CONSTRAINT CK_PlaybackSession_RegionalCountry CHECK(RegionalCountry IS NULL OR
 (LEN(RegionalCountry)=2 AND RegionalCountry COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]' AND DrmPackageId IS NULL));
COMMIT;
