SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.DiscoverySelection(
 TenantId uniqueidentifier NOT NULL, CenterId uniqueidentifier NOT NULL, ContentId uniqueidentifier NOT NULL, Position int NOT NULL,
 CONSTRAINT PK_DiscoverySelection PRIMARY KEY(TenantId,CenterId,ContentId),
 CONSTRAINT UQ_DiscoverySelection_Position UNIQUE(TenantId,CenterId,Position),
 CONSTRAINT CK_DiscoverySelection_Position CHECK(Position BETWEEN 1 AND 50),
 CONSTRAINT FK_DiscoverySelection_Content FOREIGN KEY(TenantId,ContentId) REFERENCES dbo.LibraryContent(TenantId,Id));
COMMIT;
