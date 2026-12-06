SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaVariant ADD IsActive bit NOT NULL CONSTRAINT DF_MediaVariant_IsActive DEFAULT 1, RetiredUtc datetimeoffset NULL;
GO
DECLARE @constraint sysname;
SELECT @constraint=kc.name FROM sys.key_constraints kc
JOIN sys.index_columns a ON a.object_id=kc.parent_object_id AND a.index_id=kc.unique_index_id AND a.key_ordinal=1
JOIN sys.index_columns b ON b.object_id=kc.parent_object_id AND b.index_id=kc.unique_index_id AND b.key_ordinal=2
JOIN sys.index_columns c ON c.object_id=kc.parent_object_id AND c.index_id=kc.unique_index_id AND c.key_ordinal=3
WHERE kc.parent_object_id=OBJECT_ID('dbo.MediaVariant') AND kc.type='UQ'
AND COL_NAME(a.object_id,a.column_id)='TenantId' AND COL_NAME(b.object_id,b.column_id)='AssetId'
AND COL_NAME(c.object_id,c.column_id)='Format'
AND NOT EXISTS(SELECT 1 FROM sys.index_columns d WHERE d.object_id=kc.parent_object_id AND d.index_id=kc.unique_index_id AND d.key_ordinal>3);
IF @constraint IS NULL THROW 50001,'Expected MediaVariant unique constraint missing.',1;
DECLARE @sql nvarchar(600)=N'ALTER TABLE dbo.MediaVariant DROP CONSTRAINT '+QUOTENAME(@constraint);
EXEC sys.sp_executesql @sql;
CREATE UNIQUE INDEX IX_MediaVariant_Active ON dbo.MediaVariant(TenantId,AssetId,Format) WHERE IsActive=1;
ALTER TABLE dbo.MediaAsset ADD ReprocessRequested bit NOT NULL CONSTRAINT DF_MediaAsset_ReprocessRequested DEFAULT 0, RequestedMaxHeight int NULL;
GO
ALTER TABLE dbo.MediaAsset ADD CONSTRAINT CK_MediaAsset_RequestedMaxHeight CHECK(RequestedMaxHeight IS NULL OR RequestedMaxHeight IN (360,480,720,1080));
COMMIT;
