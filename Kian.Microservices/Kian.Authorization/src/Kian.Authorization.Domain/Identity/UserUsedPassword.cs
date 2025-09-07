using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Identity;

public class UserUsedPassword : BaseEntity
{
    public string HashedPassword { get; set; }
    public virtual User User{ get; set; }
    public int UserId{ get; set; }
}
