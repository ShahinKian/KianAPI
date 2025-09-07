using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Advertisements.Models;

public class AddAdvertisementViewModel:BaseDto
{
    public string Advertiser { get; set; }
    public string Content { get; set; }
    public TimeSpan Duration { get; set; }
    public DateOnly? ScheduledDate { get; set; }
    public TimeOnly? SuggestedStartTime { get; set; }
}
