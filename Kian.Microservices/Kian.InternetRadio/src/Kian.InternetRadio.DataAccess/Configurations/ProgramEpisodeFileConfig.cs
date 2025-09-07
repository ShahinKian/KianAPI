using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramEpisodeFileConfig:SoftDeleteEntityDefaultConfigurationBase<ProgramEpisodeFile>
{
       public override void Configure(EntityTypeBuilder<ProgramEpisodeFile> builder)
    {
        base.Configure(builder);
        
        builder.HasOne(x=>x.ProgramEpisode)
        .WithMany(x=>x.ProgramEpisodeFiles)
        .HasForeignKey(x=>x.ProgramEpisodeId);

        builder.Property(x => x.FilePath).HasMaxLength(300).IsRequired();
        builder.Property(x => x.FileSize).HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.FileExtention).HasMaxLength(50).IsRequired();
        builder.Property(x => x.PublicId).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();

    }
}
