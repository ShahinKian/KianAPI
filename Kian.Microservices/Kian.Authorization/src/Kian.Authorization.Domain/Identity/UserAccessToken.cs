using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Identity;

public class UserAccessToken:BaseEntity
{
    public string AccessTokenHash { get; set; }
    public DateTimeOffset AccessTokenExpiresDateTime { get; set; }
    public string RefreshTokenIdHash { get; set; }
    public string RefreshTokenIdHashSource { get; set; }
    public DateTimeOffset RefreshTokenExpiresDateTime { get; set; }
    public long UserId { get; set; }
    public virtual User User{get;set;}
}
