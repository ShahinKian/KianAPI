using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class EpisodeConfig:SoftDeleteEntityDefaultConfigurationBase<Episode>
{
    public override void Configure(EntityTypeBuilder<Episode> builder)
    {
        base.Configure(builder);
        builder.HasOne(x => x.Season)
        .WithMany(x => x.Episodes)
        .HasForeignKey(x => x.SeasonId);

        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CoverImage).HasMaxLength(300).IsRequired(false);
        builder.Property(x => x.Thumbnail).HasMaxLength(200).IsRequired(false);
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.UploadDate).IsRequired();
    }
}
