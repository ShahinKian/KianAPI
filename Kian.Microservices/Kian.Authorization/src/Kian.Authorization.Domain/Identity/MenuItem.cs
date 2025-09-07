using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Identity;

public class MenuItem : BaseEntity
{
    public string Title { get; set; } // عنوان منو در UI
    public string Route { get; set; } // مسیر فرانت :"/users/edit
    public string Icon { get; set; }
    public int Order { get; set; }
    public int? ParentId { get; set; }
    public virtual MenuItem Parent{ get; set; }
    public virtual ICollection<MenuItem> ChildMenuItem { get; set; }
    
     public ICollection<MenuItemPermission> MenuItemPermissions { get; set; }

    
}
