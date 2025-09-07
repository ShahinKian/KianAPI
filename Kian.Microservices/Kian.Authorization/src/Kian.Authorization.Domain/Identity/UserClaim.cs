using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;

namespace Kian.Authorization.Domain.Identity;

public class UserClaim:IdentityUserClaim<int>
{
    public virtual User User{ get; set; }
}
