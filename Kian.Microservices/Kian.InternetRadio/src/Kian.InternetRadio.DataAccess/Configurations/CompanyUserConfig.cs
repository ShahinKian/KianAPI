using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class CompanyUserConfig:EntityDefaultConfigurationBase<CompanyUser>
{
    public override void Configure(EntityTypeBuilder<CompanyUser> builder)
    {
        base.Configure(builder);
        
        builder.HasOne(x => x.Company)
        .WithMany(x => x.CompanyUsers)
        .HasForeignKey(x => x.CompanyId);

        builder.Property(x => x.TenantRole).HasMaxLength(20).IsRequired().HasDefaultValue("Viewer");
        builder.HasIndex(x => new { x.CompanyId, x.UserId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        builder.Property(x => x.Username).HasMaxLength(150).IsRequired();
        builder.Property(x => x.JoinedAtDate).IsRequired();
        builder.HasIndex(x => x.PublicId).IsUnique();
        builder.Property(x => x.PublicId).IsRequired();
    
    }
}
