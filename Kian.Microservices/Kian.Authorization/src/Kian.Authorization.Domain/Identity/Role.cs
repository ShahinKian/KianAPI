using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;

namespace Kian.Authorization.Domain.Identity;

public class Role : IdentityRole<int>
{
    public Role()
    {

    }

    public Role(string name) : this()
    {
        Name = name;
    }
    
    public Role(string name,string description):this(name)
    {
        Description = description;
    }
    public string Description { get; set; }
}
