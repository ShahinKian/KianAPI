using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Domain.Entities;

public class SeriesContent : ContentBase
{
   
   public virtual ICollection<Season> Seasons{ get; set; }
}
