using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Core.DataAccess.Configurations;

public abstract class SoftDeleteEntityDefaultConfigurationBase<TEntity> : EntityDefaultConfigurationBase<TEntity> 
   where TEntity : class, ISoftDeleteEntity
{
    public override void Configure(EntityTypeBuilder<TEntity> builder)
    {
        base.Configure(builder);

        builder.HasQueryFilter(r => !r.IsDeleted);
        builder.HasIndex(r => r.IsDeleted).HasFilter("IsDeleted=0");
    }
}
