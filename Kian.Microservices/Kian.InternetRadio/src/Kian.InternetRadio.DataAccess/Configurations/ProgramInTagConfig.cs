using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kian.InternetRadio.DataAccess.Configurations;

public class ProgramInTagConfig :
EntityDefaultConfigurationBase<ProgramInTag>
{
    public override void Configure(EntityTypeBuilder<ProgramInTag> builder)
    {
        base.Configure(builder);
        builder.HasKey(x => new { x.ProgramId, x.TagId });
        builder.HasOne(x => x.Program)
        .WithMany(x => x.ProgramInTags)
        .HasForeignKey(x => x.ProgramId);

        builder.HasOne(x => x.Tag)
        .WithMany(x => x.ProgramInTags)
        .HasForeignKey(x => x.TagId);
    }
}
