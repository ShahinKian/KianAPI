using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public abstract class ContentBase : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public DateTimeOffset UploadDate { get; set; }
    public ContentType ContentType { get; set; }
    public MediaType MediaType { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public long VodCenterId { get; set; }
    public virtual VodCenter VodCenter { get; set; }

}
