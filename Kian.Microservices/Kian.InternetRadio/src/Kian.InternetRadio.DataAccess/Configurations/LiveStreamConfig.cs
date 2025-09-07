using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class LiveStreamConfig:SoftDeleteEntityDefaultConfigurationBase<LiveStream>
{
    public override void Configure(EntityTypeBuilder<LiveStream> builder)
    {
        base.Configure(builder);

        builder.HasOne(x => x.Company)
        .WithMany(x => x.LiveStreams)
        .HasForeignKey(x => x.CompanyId);

        builder.Property(x => x.Title).HasMaxLength(300).IsRequired();
        builder.Property(x => x.LiveUrl).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Duration).IsRequired();
        builder.Property(x => x.StartTime).IsRequired();
        builder.Property(x => x.RealaseDate).IsRequired();
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();

    }
}
