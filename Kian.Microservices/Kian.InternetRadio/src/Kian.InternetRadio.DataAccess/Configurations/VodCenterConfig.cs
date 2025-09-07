using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class VodCenterConfig : SoftDeleteEntityDefaultConfigurationBase<VodCenter>
{
    public override void Configure(EntityTypeBuilder<VodCenter> builder)
    {
        base.Configure(builder);

        builder.HasOne(x => x.Company)
        .WithMany(x => x.VodCenters)
        .HasForeignKey(x => x.CompanyId);

        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.VodType).HasMaxLength(20).HasConversion<string>();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();
    }
}
