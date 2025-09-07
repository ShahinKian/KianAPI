using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class VodCenter : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    public string Name { get; set; }
    public string Description { get; set; }
    public VodType VodType { get; set; }
    public long CompanyId { get; set; }
    public virtual Company Company { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public virtual ICollection<SeriesContent> SeriesContents { get; set; }
    public virtual ICollection<SingleContent> SingleContents { get; set; }
}
