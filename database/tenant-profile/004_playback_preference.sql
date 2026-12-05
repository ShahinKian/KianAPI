SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.PlaybackPreference(
 TenantId uniqueidentifier NOT NULL, UserId bigint NOT NULL, AudioCulture varchar(64) NULL,
 SubtitleCulture varchar(64) NULL, SubtitleMode varchar(20) NOT NULL, AudioDescription bit NOT NULL,
 UpdatedUtc datetimeoffset NOT NULL, RowVersion rowversion NOT NULL,
 CONSTRAINT PK_PlaybackPreference PRIMARY KEY(TenantId,UserId),
 CONSTRAINT CK_PlaybackPreference_User CHECK(UserId>0),
 CONSTRAINT CK_PlaybackPreference_Mode CHECK(SubtitleMode IN ('Auto','Off','Subtitles','Captions','Forced')));
COMMIT;
