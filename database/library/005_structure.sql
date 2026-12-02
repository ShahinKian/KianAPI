SET XACT_ABORT ON;
BEGIN TRANSACTION;
ALTER TABLE dbo.LibraryRelation ADD CONSTRAINT CK_LibraryRelation_Distinct CHECK(ParentId<>ChildId AND Position>0);
CREATE UNIQUE INDEX UX_LibraryRelation_Position ON dbo.LibraryRelation(TenantId,ParentId,Position);
COMMIT;
