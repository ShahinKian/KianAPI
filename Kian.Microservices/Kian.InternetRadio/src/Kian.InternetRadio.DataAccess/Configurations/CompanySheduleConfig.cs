using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class CompanySheduleConfig:
SoftDeleteEntityDefaultConfigurationBase<CompanySchedule>
{
    public override void Configure(EntityTypeBuilder<CompanySchedule> builder)
    {
        base.Configure(builder);

        builder.HasOne(x => x.Company)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.CompanyId)
        .IsRequired();

        builder.HasOne(x => x.ProgramEpisode)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.ProgramEpisodeId)
        .IsRequired(false);

        builder.HasOne(x => x.LiveStream)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.LiveStreamId)
        .IsRequired(false);
        
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();

        
        builder.Property(x => x.ScheduleStatus)
        .HasConversion<string>()
        .IsRequired();
        

    }
}
