SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.DrmPackage ADD StructuralVersion int NULL, StructuralPackageSha256 varchar(64) NULL,
 StructuralVerifiedUtc datetimeoffset NULL, StructuralVerifiedBy bigint NULL,
 StructuralArtifactCount int NULL, StructuralByteCount bigint NULL;
GO
ALTER TABLE dbo.DrmPackage ADD CONSTRAINT CK_DrmPackage_StructuralEvidence CHECK (
 (StructuralVersion IS NULL AND StructuralPackageSha256 IS NULL AND StructuralVerifiedUtc IS NULL AND StructuralVerifiedBy IS NULL AND StructuralArtifactCount IS NULL AND StructuralByteCount IS NULL)
 OR (StructuralVersion IS NOT NULL AND StructuralVersion>0 AND StructuralPackageSha256 IS NOT NULL AND PackageSha256 IS NOT NULL AND StructuralPackageSha256=PackageSha256
 AND StructuralVerifiedUtc IS NOT NULL AND StructuralVerifiedBy IS NOT NULL AND StructuralVerifiedBy>0
 AND StructuralArtifactCount IS NOT NULL AND StructuralArtifactCount>0 AND StructuralByteCount IS NOT NULL AND StructuralByteCount>0));
COMMIT;
