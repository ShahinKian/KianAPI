using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Authorization.DataAccess.Configurations;

public class UserConfig:SoftDeleteEntityDefaultConfigurationBase<User>
{
    public override void Configure(EntityTypeBuilder<User> builder)
    {
        base.Configure(builder);
        builder.HasIndex(x=>x.Email).IsUnique();
        builder.Property(x=>x.Email).HasMaxLength(100).IsRequired(false);
        builder.HasIndex(x=>x.PhoneNumber).IsUnique();
        builder.Property(x=>x.PhoneNumber).HasMaxLength(20).IsRequired(true);
        builder.Property(x=>x.FisrtName).HasMaxLength(200).IsRequired();
        builder.Property(x=>x.LastName).HasMaxLength(200).IsRequired();
        builder.HasIndex(x=>x.Username);
        builder.Property(x=>x.Username).HasMaxLength(200).IsRequired();
        builder.Property(x=>x.UserPhoto).HasMaxLength(300).IsRequired(false);


    }
}
