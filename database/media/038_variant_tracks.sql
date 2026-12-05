SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaVariantTrack(
 TenantId uniqueidentifier NOT NULL,AssetId uniqueidentifier NOT NULL,VariantId uniqueidentifier NOT NULL,
 Rendition varchar(8) NOT NULL,SourceIndex int NOT NULL,Kind varchar(10) NOT NULL,Language varchar(64) NOT NULL,
 IsDefault bit NOT NULL,Original bit NOT NULL,Dubbed bit NOT NULL,AudioDescription bit NOT NULL,HearingImpaired bit NOT NULL,Forced bit NOT NULL,
 CONSTRAINT PK_MediaVariantTrack PRIMARY KEY(TenantId,AssetId,VariantId,Rendition),
 CONSTRAINT FK_MediaVariantTrack_Variant FOREIGN KEY(TenantId,AssetId,VariantId) REFERENCES dbo.MediaVariant(TenantId,AssetId,Id) ON DELETE CASCADE,
 CONSTRAINT CK_MediaVariantTrack_Index CHECK(SourceIndex>=0),
 CONSTRAINT CK_MediaVariantTrack_Kind CHECK((Kind='audio' AND Rendition IN ('a0','a1','a2','a3','a4','a5','a6','a7')) OR
 (Kind='subtitle' AND Rendition IN ('s0','s1','s2','s3','s4','s5','s6','s7'))));
COMMIT;
