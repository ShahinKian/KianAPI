using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Authorization.Business.Login.Models;

public class LoginResultViewModel
{
    public string Username { get; set; }
    public string[] RoleNames { get; set; }
    public string DisplayName { get; set; }
    public string UserPhoto { get; set; }
    public string AccessToken { get; set; }
    public string RefreshToken { get; set; }
}
