using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Entities;

// Retain the existing SQL schema and long identity keys.
public class User : BaseEntity, ISoftDeleteEntity
{
    public string Username { get; set; }
    public string FisrtName { get; set; }
    public string LastName { get; set; }
    public string Email { get; set; }
    public bool EmailConfirmed { get; set; }
    public string PhoneNumber { get; set; }
    public bool PhoneNumberConfirmed { get; set; }
    public string PasswordHashed { get; set; }
    public string SerialNumber { get; set; }
    public string UserPhoto { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public DateTimeOffset? LastLoginDateUtc { get; set; }
    public int AccessFaildCount { get; set; }
    public DateTimeOffset? LokoutEnabledUtc { get; set; }
    public DateTimeOffset? LokoutEndDateUtc { get; set; }
    public bool TwoFactorEnabled { get; set; }

    [NotMapped]
    public string DisplayName
    {
        get
        {
            var name = $"{FisrtName} {LastName}".Trim();
            return string.IsNullOrWhiteSpace(name) ? Username : name;
        }
    }

    public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    public ICollection<UserToken> UserTokens { get; set; } = new List<UserToken>();
}
