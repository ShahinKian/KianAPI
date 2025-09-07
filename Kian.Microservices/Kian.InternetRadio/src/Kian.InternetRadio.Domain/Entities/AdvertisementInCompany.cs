using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Domain.Entities;

public class AdvertisementInCompany
{
    public long CompanyId { get; set; }
    public virtual Company Company { get; set; }
    public long AdvertisementId { get; set; }
    public virtual Advertisement Advertisement { get; set; }
    
}
