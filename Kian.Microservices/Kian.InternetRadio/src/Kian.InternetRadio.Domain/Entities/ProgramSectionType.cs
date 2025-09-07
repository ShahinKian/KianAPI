using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class ProgramSectionType : 
BaseEntity, ISoftDeleteEntity
{
    public string Name { get; set; }
    public bool IsDeleted { get ; set ; }
    public DateTimeOffset? DeletedOnUtc { get ; set; }
}
