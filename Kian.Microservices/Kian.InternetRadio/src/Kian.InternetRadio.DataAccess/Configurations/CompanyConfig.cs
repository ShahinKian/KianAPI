using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class CompanyConfig:SoftDeleteEntityDefaultConfigurationBase<Company>
{
    public override void Configure(EntityTypeBuilder<Company> builder)
    {
        base.Configure(builder);// use default settings

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Logo).HasMaxLength(500).IsRequired(false);
        builder.Property(x => x.Url).HasMaxLength(200).IsRequired(false);
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();

        
    }
}
