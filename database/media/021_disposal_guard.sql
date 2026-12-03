SET XACT_ABORT ON;
ALTER TABLE dbo.MediaVariantDisposal ADD DeletionStarted bit NOT NULL CONSTRAINT DF_MediaVariantDisposal_DeletionStarted DEFAULT 0;
