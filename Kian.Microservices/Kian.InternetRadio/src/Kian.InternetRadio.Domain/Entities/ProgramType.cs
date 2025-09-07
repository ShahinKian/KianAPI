using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;
/// <summary>
/// Get Represent Ptogram type
/// for genre example news,music,sport
/// </summary>
public class ProgramType : BaseEntity, 
   ISoftDeleteEntity
{
    public string Name { get; set; }
    public bool IsDeleted { get ; set ; }
    public DateTimeOffset? DeletedOnUtc { get; set; }

    public virtual ICollection<Program> Programs{get;set;}
}
