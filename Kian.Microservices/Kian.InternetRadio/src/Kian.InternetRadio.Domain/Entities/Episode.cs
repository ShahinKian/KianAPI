using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class Episode : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public TimeSpan Duration { get; set; }
    public string Thumbnail { get; set; }
    public DateTimeOffset UploadDate { get; set; }
    public int Order { get; set; }
    public long? SeasonId { get; set; }
    public virtual Season Season { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public bool IsActive { get; set; }
    public virtual ICollection<MediaFile> MediaFiles{ get; set; }= new List<MediaFile>();

}
