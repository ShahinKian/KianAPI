using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Advertisements.Models;

public class AdvertisementViewModel:BaseDto
{
    public string Advertiser { get; set; }
    public string Content { get; set; }
    public int Duration { get; set; }
    public string ScheduledDateShamsi { get; set; }
    public string SuggestedStartTime { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public string DeletedOnUtcShamsi { get; set;}
}
