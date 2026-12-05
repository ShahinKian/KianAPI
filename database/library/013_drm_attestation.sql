SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackage ADD SourceSha256 varchar(64) NULL,PackageSha256 varchar(64) NULL,
 VerifiedUtc datetimeoffset NULL,VerifiedBy bigint NULL;
GO
ALTER TABLE dbo.DrmPackage ADD CONSTRAINT CK_DrmPackage_Verification CHECK(Status<>'Verified' OR
 (SourceSha256 IS NOT NULL AND LEN(SourceSha256)=64 AND PackageSha256 IS NOT NULL AND LEN(PackageSha256)=64
 AND VerifiedUtc IS NOT NULL AND VerifiedBy IS NOT NULL AND VerifiedBy>0));
COMMIT;
