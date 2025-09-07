using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class Season : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    public int Number { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public long SeriesContentId { get; set; }
    public virtual SeriesContent SeriesContent { get; set; }
    public virtual ICollection<Episode> Episodes { get; set; }

}
