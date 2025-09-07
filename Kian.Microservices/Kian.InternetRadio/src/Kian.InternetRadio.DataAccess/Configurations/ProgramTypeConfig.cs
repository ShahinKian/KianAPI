using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramTypeConfig:
  SoftDeleteEntityDefaultConfigurationBase<ProgramType>
{
    public override void Configure(EntityTypeBuilder<ProgramType> builder)
    {
         base.Configure(builder);// use default settings

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();

    } 
}
