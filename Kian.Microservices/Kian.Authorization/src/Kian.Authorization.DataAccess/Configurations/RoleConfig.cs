using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Configurations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Authorization.DataAccess.Configurations;

public class RoleConfig : EntityDefaultConfigurationBase<Role>
{
    public override void Configure(EntityTypeBuilder<Role> builder)
    {
        base.Configure(builder);
        builder.Property(x => x.RoleName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired(false);

    }
}
