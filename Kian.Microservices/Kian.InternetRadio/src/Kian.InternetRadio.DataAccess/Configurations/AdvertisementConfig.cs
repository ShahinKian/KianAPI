using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class AdvertisementConfig:SoftDeleteEntityDefaultConfigurationBase<Advertisement>
{
    public override void Configure(EntityTypeBuilder<Advertisement> builder)
    {
        base.Configure(builder);
        builder.Property(x => x.Advertiser).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Content).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();
        builder.Property(x => x.Duration).IsRequired();

    }
}
