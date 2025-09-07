using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.CompanySchedules.Models;

public class CompanyScheduleViewModel
{
    public string CompanyName { get; set; }
    public string ProgramName { get; set; }
    public string LiveStreamName { get; set; }
    public string ProgramEpisodeName { get; set; }
    public string BroadcastDateShamsi { get; set; }
    public int Duration { get; set; }
    public string StartTime { get; set; }
    public string EndTime { get; set; }
    public bool Repeat { get; set; }
    public bool IsAdvertisement { get; set; } = false;
    public string AdvertisementName { get; set; }
}
