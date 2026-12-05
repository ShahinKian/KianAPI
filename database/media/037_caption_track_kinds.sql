SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.MediaCaption ADD Kind varchar(20) NOT NULL CONSTRAINT DF_MediaCaption_Kind DEFAULT 'Subtitles';
GO
ALTER TABLE dbo.MediaCaption ADD CONSTRAINT CK_MediaCaption_Kind CHECK(Kind IN ('Subtitles','Captions','Forced'));
DECLARE @constraint sysname;
SELECT @constraint=kc.name
FROM sys.key_constraints kc
JOIN sys.index_columns ic ON ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id AND ic.key_ordinal>0
JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
WHERE kc.parent_object_id=OBJECT_ID('dbo.MediaCaption') AND kc.type='UQ'
GROUP BY kc.name
HAVING COUNT(*)=3 AND SUM(CASE WHEN c.name IN ('TenantId','AssetId','Language') THEN 1 ELSE 0 END)=3;
IF @constraint IS NULL THROW 51000,'Expected caption language constraint missing',1;
DECLARE @dropSql nvarchar(512);
SET @dropSql=N'ALTER TABLE dbo.MediaCaption DROP CONSTRAINT '+QUOTENAME(@constraint);
EXEC sys.sp_executesql @dropSql;
ALTER TABLE dbo.MediaCaption ADD CONSTRAINT UQ_MediaCaption_Track UNIQUE(TenantId,AssetId,Language,Kind);
COMMIT;
