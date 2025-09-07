using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class SeriesContentConfig:SoftDeleteEntityDefaultConfigurationBase<SeriesContent>
{
    public override void Configure(EntityTypeBuilder<SeriesContent> builder)
    {
        base.Configure(builder);
        builder.HasOne(x => x.VodCenter)
        .WithMany(x => x.SeriesContents)
        .HasForeignKey(x => x.VodCenterId);
        
        builder.Property(x => x.CoverImage).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Description).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(20).HasConversion<string>();
        builder.Property(x => x.MediaType).HasMaxLength(20).HasConversion<string>();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();
        builder.Property(x => x.UploadDate).IsRequired();

    }
}
