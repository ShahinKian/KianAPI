using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper.Configuration.Conventions;

namespace Kian.Authorization.Business.Login.Models;

public class UserProfileViewModel
{
    public string Username { get; set; }
    public string UserPhoto { get; set; }
    public string DisplayName { get; set; }
}
