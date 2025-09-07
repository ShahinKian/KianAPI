using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.CompanySchedules.Models;

public class EditCompanyScheduleViewModel
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long? ProgramId { get; set; }
    public long? LiveStreamId { get; set; }
    public bool IsLiveStream { get; set; }
    public long? ProgramEpisodeId { get; set; }
    public DateOnly BroadcastDate { get; set; }
    public TimeSpan Duration { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool Repeat { get; set; }
    public bool IsAdvertisement { get; set; } = false;
    public long? AdvertisementId { get; set; }
}
