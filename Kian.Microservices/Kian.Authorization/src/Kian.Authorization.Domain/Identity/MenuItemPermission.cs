using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Authorization.Domain.Identity;

public class MenuItemPermission
{
    public long MenuItemId { get; set; }
    public virtual MenuItem MenuItem { get; set; }

    public long PermissionId { get; set; }
    public virtual Permission Permission{ get; set; }
}
