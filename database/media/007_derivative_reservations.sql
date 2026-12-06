SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaAsset ADD ReservedDerivativeBytes bigint NOT NULL CONSTRAINT DF_MediaAsset_ReservedDerivativeBytes DEFAULT 0;
GO
ALTER TABLE dbo.MediaAsset ADD CONSTRAINT CK_MediaAsset_ReservedDerivativeBytes CHECK(ReservedDerivativeBytes>=0);
COMMIT;
