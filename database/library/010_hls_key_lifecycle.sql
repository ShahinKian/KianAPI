SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.HlsKeyVersion (
 Version varchar(32) NOT NULL PRIMARY KEY, Status nvarchar(20) NOT NULL CHECK(Status IN ('Staged','Active','Retired','Revoked')),
 CreatedUtc datetimeoffset NOT NULL, CreatedBy bigint NOT NULL, ActivatedUtc datetimeoffset NULL,
 RetiredUtc datetimeoffset NULL, RevokedUtc datetimeoffset NULL, RowVersion rowversion NOT NULL);
CREATE UNIQUE INDEX UX_HlsKeyVersion_Active ON dbo.HlsKeyVersion(Status) WHERE Status='Active';
CREATE TABLE dbo.HlsKeyLifecycleAudit (
 Id uniqueidentifier NOT NULL PRIMARY KEY, Version varchar(32) NOT NULL,
 Action nvarchar(20) NOT NULL CHECK(Action IN ('Stage','Activate','Retire','Revoke')),
 ActorId bigint NOT NULL, CreatedUtc datetimeoffset NOT NULL);
CREATE INDEX IX_HlsKeyLifecycleAudit_Version ON dbo.HlsKeyLifecycleAudit(Version,CreatedUtc);
COMMIT;
