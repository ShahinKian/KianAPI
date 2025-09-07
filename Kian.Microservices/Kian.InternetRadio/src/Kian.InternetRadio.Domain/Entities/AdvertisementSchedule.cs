using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class AdvertisementSchedule : 
BaseEntity, IActiveEntity, ISoftDeleteEntity
{

    public AdvertisementPosition Position { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    public bool IsActive { get; set; }
}
