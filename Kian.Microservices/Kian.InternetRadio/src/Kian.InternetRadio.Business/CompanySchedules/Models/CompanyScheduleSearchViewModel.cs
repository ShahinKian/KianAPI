using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Business.CompanySchedules.Models;

public class CompanyScheduleSearchViewModel
{
    [FromQuery]
    public DateOnly? RealaseDateSearch { get; set; }
    [FromQuery]
    public Guid? CompanyId { get; set; }
    [FromQuery]
    public int PageNumber { get; set; }
    [FromQuery]
    public int PageSize { get; set; } = 10;

}
