using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Configurations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Authorization.DataAccess.Configurations;

public class UserRoleConfig:EntityDefaultConfigurationBase<UserRole>
{
    public override void Configure(EntityTypeBuilder<UserRole> builder)
    {
        base.Configure(builder);
        builder.HasKey(ur=>new {ur.UserId,ur.RoleId});
        builder.HasOne(x=>x.Role)
        .WithMany(x=>x.UserRoles)
        .HasForeignKey(x=>x.RoleId);

        builder.HasOne(x=>x.User)
        .WithMany(x=>x.UserRoles)
        .HasForeignKey(x=>x.UserId);
    }
}
