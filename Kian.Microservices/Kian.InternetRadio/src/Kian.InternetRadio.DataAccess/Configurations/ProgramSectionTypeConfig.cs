using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramSectionTypeConfig:
SoftDeleteEntityDefaultConfigurationBase<ProgramSectionType>
{
    public override void Configure(EntityTypeBuilder<ProgramSectionType> builder)
    {
        base.Configure(builder);
        builder.Property(x=>x.Name).HasMaxLength(100);
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();

    }
}
