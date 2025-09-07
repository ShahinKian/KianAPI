using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class LiveStream:
BaseEntity,IAuditableEntity,ISoftDeleteEntity
{
    public long CompanyId { get; set; }
    public virtual Company Company{get;set;}    
    public string Title { get; set; }
    public string LiveUrl{get;set;}
    public string PosterFilePath{get;set;}
    public DateOnly RealaseDate{get;set;}
    public TimeSpan Duration { get; set; }
    public TimeOnly StartTime{get;set;}
    public TimeOnly EndTime{get;set;}
    public int ViewerCount{get;set;}
    public string Username { get; set; }
    //soft delete entities
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    

    public virtual ICollection<LiveStreamInTag> LiveStreamInTags{get;set;}
    public virtual ICollection<CompanySchedule> CompanySchedules{get;set;}

}
