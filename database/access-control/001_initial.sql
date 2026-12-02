SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.TenantAccessRole (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Name nvarchar(100) NOT NULL,
 NormalizedName nvarchar(100) NOT NULL, UNIQUE(TenantId,Id), UNIQUE(TenantId,NormalizedName));
CREATE TABLE dbo.TenantRolePermission (
 TenantId uniqueidentifier NOT NULL, RoleId uniqueidentifier NOT NULL, Permission nvarchar(100) NOT NULL,
 PRIMARY KEY(TenantId,RoleId,Permission), FOREIGN KEY(TenantId,RoleId) REFERENCES dbo.TenantAccessRole(TenantId,Id) ON DELETE CASCADE);
CREATE TABLE dbo.TenantRoleAssignment (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, RoleId uniqueidentifier NOT NULL,
 UserId bigint NOT NULL CHECK(UserId>0), MembershipId uniqueidentifier NOT NULL, CenterId uniqueidentifier NULL,
 UNIQUE(TenantId,UserId,MembershipId,RoleId,CenterId), FOREIGN KEY(TenantId,RoleId) REFERENCES dbo.TenantAccessRole(TenantId,Id));
CREATE TABLE dbo.TenantSecurityAudit (
 Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL, ActorId bigint NOT NULL,
 Action nvarchar(100) NOT NULL, ResourceId uniqueidentifier NOT NULL, SubjectUserId bigint NULL, CreatedUtc datetimeoffset NOT NULL);
CREATE INDEX IX_TenantSecurityAudit_Tenant_Date ON dbo.TenantSecurityAudit(TenantId,CreatedUtc);
COMMIT;
