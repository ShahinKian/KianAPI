using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class Tag : 
BaseEntity, ISoftDeleteEntity, IAuditableEntity
{
    public string Name { get; set; }
    public string Description { get; set; }
    public string Color { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }

    public virtual ICollection<ProgramInTag> ProgramInTags { get; set; }
    public virtual ICollection<LiveStreamInTag> LiveStreamInTags{get;set;}
    
}
