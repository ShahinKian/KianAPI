using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Identity;

public class Permission : BaseEntity
{
    public string Name { get; set; }
    public string Description { get; set; }
    public ScopeType ScopeType { get; set; }
    public string Module { get; set; }
    
    public ICollection<ApiEndpoint> ApiEndpoints { get; set; }
    public ICollection<MenuItemPermission> MenuItemPermissions { get; set; }


}
