SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.MediaWatermarkPolicy (
 TenantId uniqueidentifier NOT NULL PRIMARY KEY, Enabled bit NOT NULL, Text nvarchar(100) NOT NULL,
 Position nvarchar(20) NOT NULL CHECK(Position IN ('TopLeft','TopRight','BottomLeft','BottomRight')),
 OpacityPercent int NOT NULL CHECK(OpacityPercent BETWEEN 15 AND 100),
 Revision uniqueidentifier NOT NULL, RowVersion rowversion NOT NULL);
ALTER TABLE dbo.MediaVariant ADD WatermarkRevision uniqueidentifier NULL;
COMMIT;
