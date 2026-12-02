using System;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Entities;

public class UserToken : BaseEntity
{
    public long UserId { get; set; }
    public User User { get; set; }
    public string AccessTokenHash { get; set; }
    public string RefreshTokenIdHash { get; set; }
    public string RefreshTokenIdHashSource { get; set; }
    public DateTimeOffset AccessTokenExpiresDateTime { get; set; }
    public DateTimeOffset RefreshTokenExpiresDateTime { get; set; }
}
