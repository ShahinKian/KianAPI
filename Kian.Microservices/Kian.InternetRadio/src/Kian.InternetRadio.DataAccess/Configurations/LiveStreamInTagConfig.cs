using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class LiveStreamInTagConfig : EntityDefaultConfigurationBase<LiveStreamInTag>
{
    public override void Configure(EntityTypeBuilder<LiveStreamInTag> builder)
    {
        base.Configure(builder);
        builder.HasKey(x => new { x.LiveStreamId, x.TagId });
        builder.HasOne(x => x.LiveStream)
        .WithMany(x => x.LiveStreamInTags)
        .HasForeignKey(x => x.LiveStreamId);

        builder.HasOne(x => x.Tag)
        .WithMany(x => x.LiveStreamInTags)
        .HasForeignKey(x => x.TagId);
    }
}
