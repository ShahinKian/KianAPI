using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Domain.Entities;

public class SingleContent : ContentBase
{
    public TimeSpan Duration { get; set; }
    public string Thumbnail { get; set; }
    public virtual ICollection<MediaFile> MediaFiles{ get; set; }= new List<MediaFile>();
}
