using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramConfig:SoftDeleteEntityDefaultConfigurationBase<Program>
{
    public override void Configure(EntityTypeBuilder<Program> builder)
    {
        base.Configure(builder); // use default settings

        builder.HasOne(x=>x.Company)
        .WithMany(x=>x.Programs)
        .HasForeignKey(x=>x.CompanyId);

        builder.HasOne(x=>x.ProgramType)
        .WithMany(x=>x.Programs)
        .HasForeignKey(x=>x.ProgramTypeId);

        builder.Property(x=>x.Title).HasMaxLength(100).IsRequired();
        builder.Property(x=>x.Description).IsRequired(false);
        builder.Property(x=>x.PosterFilePath).HasMaxLength(300).IsRequired(false);
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();

    }
}
