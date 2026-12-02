using System.Collections.Generic;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Entities;

public class Role : BaseEntity
{
    public string RoleName { get; set; }
    public string Description { get; set; }
    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
}
