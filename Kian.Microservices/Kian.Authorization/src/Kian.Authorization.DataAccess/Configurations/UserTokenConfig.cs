using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Configurations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Authorization.DataAccess.Configurations;

public class UserTokenConfig:EntityDefaultConfigurationBase<UserToken>
{
    public override void Configure(EntityTypeBuilder<UserToken> builder)
    {
        base.Configure(builder);
        builder.HasOne(x=>x.User).WithMany(x=>x.UserTokens).HasForeignKey(x=>x.UserId);
        builder.Property(x=>x.AccessTokenHash).HasMaxLength(200).IsRequired();
        builder.Property(x=>x.RefreshTokenIdHash).HasMaxLength(200).IsRequired();
    }
}
