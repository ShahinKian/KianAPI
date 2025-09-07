using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.CompanySchedules.Models;

public class CheckDateViewModel
{
    public long CompanyId { get; set; }
    public DateOnly RequestBrodcastDate { get; set; }
    public TimeOnly StartTimeRequest { get; set; }
    public TimeOnly EndTimeRequest { get; set; }
    
}
