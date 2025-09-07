using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class CompanyScheduleConfig:SoftDeleteEntityDefaultConfigurationBase<CompanySchedule>
{
    public override void Configure(EntityTypeBuilder<CompanySchedule> builder)
    {
        base.Configure(builder);
        builder.HasOne(x => x.Company)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.CompanyId);

        builder.HasOne(x => x.Program)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.ProgramId)
        .IsRequired(false);

        builder.HasOne(x => x.LiveStream)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.LiveStreamId)
        .IsRequired(false);

        builder.HasOne(x => x.ProgramEpisode)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.ProgramEpisodeId)
        .IsRequired(false);

        builder.HasOne(x => x.Advertisement)
        .WithMany(x => x.CompanySchedules)
        .HasForeignKey(x => x.AdvertisementId)
        .IsRequired(false);

    }
}
