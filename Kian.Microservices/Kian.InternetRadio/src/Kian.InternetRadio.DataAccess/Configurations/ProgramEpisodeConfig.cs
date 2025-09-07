using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramEpisodeConfig :
SoftDeleteEntityDefaultConfigurationBase<ProgramEpisode>
{
    public override void Configure(EntityTypeBuilder<ProgramEpisode> builder)
    {
        base.Configure(builder);

        builder.HasOne(x => x.Program)
        .WithMany(x => x.ProgramEpisodes)
        .HasForeignKey(x => x.ProgramId);

        builder.Property(x => x.PosterFilePath)
        .HasMaxLength(300)
        .IsRequired(false);

        builder.Property(x => x.Duration).IsRequired();
        builder.Property(x => x.StartTime).IsRequired();
        builder.Property(x => x.EndTime).IsRequired();
        builder.Property(x => x.RealaseDate).IsRequired();
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();


    }
}
