namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantAccessRole
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public ICollection<TenantRolePermission> Permissions { get; set; } = [];
}

public sealed class TenantRolePermission
{
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public string Permission { get; set; } = "";
}

public sealed class TenantRoleAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public long UserId { get; set; }
    public Guid MembershipId { get; set; }
    public Guid? CenterId { get; set; }
}

public sealed class TenantSecurityAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public long ActorId { get; set; }
    public string Action { get; set; } = "";
    public Guid ResourceId { get; set; }
    public long? SubjectUserId { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
