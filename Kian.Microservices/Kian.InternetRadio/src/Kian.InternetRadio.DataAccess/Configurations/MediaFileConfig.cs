using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class MediaFileConfig : SoftDeleteEntityDefaultConfigurationBase<MediaFile>
{
    public override void Configure(EntityTypeBuilder<MediaFile> builder)
    {
        base.Configure(builder);

        builder.HasOne(x => x.Episode)
        .WithMany(x => x.MediaFiles)
        .HasForeignKey(x => x.EpisodeId)
        .OnDelete(DeleteBehavior.Cascade)
        .IsRequired(false);

        builder.HasOne(x => x.SingleContent)
        .WithMany(x => x.MediaFiles)
        .HasForeignKey(x => x.SingleContentId)
        .OnDelete(DeleteBehavior.Cascade)
        .IsRequired(false);

        builder.Property(x => x.Language).HasConversion<string>().IsRequired();
        builder.Property(x => x.FileType).HasConversion<string>().IsRequired();
        builder.Property(x => x.Format).HasConversion<string>().IsRequired();
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();


    }
}
