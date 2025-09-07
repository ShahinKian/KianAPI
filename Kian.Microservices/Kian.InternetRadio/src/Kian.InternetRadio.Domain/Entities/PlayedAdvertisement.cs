using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class PlayedAdvertisement : BaseEntity
{
    public long AdvertisementId { get; set; }
    public virtual Advertisement Advertisement { get; set; }
    public long CompanyScheduleId { get; set; } 
    public virtual CompanySchedule CompanySchedule { get; set; }
    public AdvertisementPosition Position { get; set; } 
}
