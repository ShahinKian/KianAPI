using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class SeasonConfig:SoftDeleteEntityDefaultConfigurationBase<Season>
{
    public override void Configure(EntityTypeBuilder<Season> builder)
    {
        base.Configure(builder);
        builder.HasOne(x => x.SeriesContent)
        .WithMany(x => x.Seasons)
        .HasForeignKey(x => x.SeriesContentId)
        .OnDelete(DeleteBehavior.Cascade);
        
        builder.Property(x => x.CoverImage).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Number).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();


    }
}
