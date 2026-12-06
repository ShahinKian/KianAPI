using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.Core.DataAccess.Context;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;
using Kian.InternetRadio.DataAccess.Configurations;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Context;

public class RadioDbContext(DbContextOptions<RadioDbContext> options) : ProjectDbContext(options)
{

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Ignore<BaseEntity>();
        modelBuilder.Ignore<ContentBase>();
        //Register configurations when use generics EntityDefaultBase
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RadioDbContext).Assembly);

        // This should be placed here, at the end.
        modelBuilder.AddAuditableShadowProperties();
    }

    #region Register Entities
    public virtual DbSet<Company> Companies { get; set; }
    public virtual DbSet<Program> Programs { get; set; }
    public virtual DbSet<ProgramType> ProgramTypes { get; set; }
    public virtual DbSet<ProgramInTag> ProgramInTags { get; set; }
    public virtual DbSet<ProgramSectionType> ProgramSectionTypes { get; set; }
    public virtual DbSet<ProgramEpisode> ProgramEpisodes { get; set; }
    public virtual DbSet<ProgramEpisodeFile> ProgramEpisodeFiles { get; set; }
    public virtual DbSet<Tag> Tags { get; set; }
    public virtual DbSet<LiveStream> LiveStreams { get; set; }
    public virtual DbSet<LiveStreamInTag> LiveStreamInTags { get; set; }
    public virtual DbSet<CompanyUser> CompanyUsers { get; set; }
    public virtual DbSet<CompanySchedule> CompanySchedules { get; set; }
    public virtual DbSet<SingleContent> SingleContents { get; set; }
    public virtual DbSet<SeriesContent> SeriesContents { get; set; }
    public virtual DbSet<Advertisement> Advertisements { get; set; }
    public virtual DbSet<Season> Seasons { get; set; }
    public virtual DbSet<Episode> Episodes { get; set; }
    public virtual DbSet<VodCenter> VodCenters { get; set; }
    public virtual DbSet<MediaFile> MediaFiles { get; set; }

    #endregion

}
