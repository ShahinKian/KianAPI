SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.UserLocalePreference(
 TenantId uniqueidentifier NOT NULL, UserId bigint NOT NULL, Culture varchar(64) NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_UserLocalePreference PRIMARY KEY(TenantId,UserId),
 CONSTRAINT CK_UserLocalePreference_User CHECK(UserId>0));
COMMIT;
