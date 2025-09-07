using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class AdvertisementInCompanyConfig : EntityDefaultConfigurationBase<AdvertisementInCompany>
{
    public override void Configure(EntityTypeBuilder<AdvertisementInCompany> builder)
    {
        base.Configure(builder);
        builder.HasKey(x => new { x.CompanyId, x.AdvertisementId });
        builder.HasOne(x => x.Advertisement)
        .WithMany(x => x.AdvertisementInCompanies)
        .HasForeignKey(x => x.AdvertisementId);

        builder.HasOne(x => x.Company)
       .WithMany(x => x.AdvertisementInCompanies)
       .HasForeignKey(x => x.CompanyId);
    }
}
