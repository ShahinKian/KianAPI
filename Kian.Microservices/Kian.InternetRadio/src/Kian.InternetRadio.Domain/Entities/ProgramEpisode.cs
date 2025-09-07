using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class ProgramEpisode : 
BaseEntity, ISoftDeleteEntity, IAuditableEntity
{
    public long ProgramId { get; set; }
    public virtual Program Program { get; set; }
    public string Title { get; set; }
    public string PosterFilePath { get; set; }
    public DateOnly RealaseDate{get;set;}
    public TimeOnly StartTime{get;set;}
    public TimeOnly EndTime{get;set;}
    public TimeSpan Duration { get; set; }
    public bool IsPlayed { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }

    public virtual ICollection<CompanySchedule> CompanySchedules{get;set;}
    public virtual ICollection<ProgramEpisodeFile> ProgramEpisodeFiles{get;set;}
}
