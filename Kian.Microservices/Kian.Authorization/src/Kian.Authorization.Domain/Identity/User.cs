using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;

namespace Kian.Authorization.Domain.Identity;

public class User : IdentityUser<int>
{
    public User()
    {

    }

    public string FirstName { get; set; }
    public string LastName { get; set; }
    public string DisplayName
    {
        get
        {
            var displayName = $"{FirstName} {LastName}";
            return string.IsNullOrWhiteSpace(displayName) ? UserName : displayName;
        }
    }
    
    public string PhotoFileName { get; set; }
    public DateTime? BirthDate { get; set; }
    public DateTime? CreateDateTime { get; set; }
    public DateTime? LastVisitDateTime { get; set; }
    public bool IsEmailPublic { get; set; }
    public string Location { set; get; }
    public bool IsActive { get; set; } = true;

}
