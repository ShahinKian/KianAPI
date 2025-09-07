using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class CompanySchedule :
BaseEntity,
ISoftDeleteEntity,
IAuditableEntity
{
    public long CompanyId { get; set; }
    public virtual Company Company { get; set; }
    public long? ProgramId { get; set; }
    public virtual Program Program { get; set; }
    public long? LiveStreamId { get; set; }
    public virtual LiveStream LiveStream { get; set; }
    public bool IsLiveStream { get; set; }
    public long? ProgramEpisodeId { get; set; }
    public virtual ProgramEpisode ProgramEpisode { get; set; }
    public DateOnly BroadcastDate { get; set; }
    public TimeSpan Duration { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool Repeat { get; set; }
    public bool IsAdvertisement { get; set; } = false;
    public long? AdvertisementId { get; set; }
    public virtual Advertisement Advertisement { get; set; }
    public  ScheduleStatus ScheduleStatus { get; set; }  
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
}
