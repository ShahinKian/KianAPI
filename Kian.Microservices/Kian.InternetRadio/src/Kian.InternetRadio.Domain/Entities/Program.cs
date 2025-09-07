using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class Program : BaseEntity,
   IAuditableEntity, ISoftDeleteEntity
{
    public long CompanyId { get; set; }
    public virtual Company Company { get; set; }

    public long ProgramTypeId { get; set; }
    public virtual ProgramType ProgramType { get; set; }
    public string Title { get; set; }
    public string PosterFilePath { get; set; }
    public string Description { get; set; }
    public TimeSpan Duration { get; set; }
    public bool IsMultiSection { get; set; }
    public string Username { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }

    public virtual ICollection<ProgramEpisode> ProgramEpisodes { get; set; }
    public virtual ICollection<ProgramInTag> ProgramInTags { get; set; }
    public virtual ICollection<CompanySchedule> CompanySchedules { get; set; }

}
