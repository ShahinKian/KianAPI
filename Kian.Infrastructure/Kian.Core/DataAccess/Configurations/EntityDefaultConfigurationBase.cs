using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.Core.DataAccess.Configurations;

public abstract class EntityDefaultConfigurationBase<TEntity>
 : IEntityTypeConfiguration<TEntity> where TEntity : class
{
    public virtual void Configure(EntityTypeBuilder<TEntity> builder)
    {
        ArgumentNullException.ThrowIfNull(nameof(builder));

        var tableName = builder.GetType().GetGenericArguments()[0].Name;
        builder.ToTable(tableName);
    }
}
