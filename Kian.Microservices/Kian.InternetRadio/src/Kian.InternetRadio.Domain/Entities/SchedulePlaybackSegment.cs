using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class SchedulePlaybackSegment : BaseEntity
{

    public long? ProgramEpisodeId { get; set; }
    public virtual ProgramEpisode ProgramEpisode { get; set; }
    public long? LiveStreamId { get; set; }    // مرجع پخش زنده (nullable برای امکان عدم وجود پخش زنده)
    public virtual LiveStream LiveStream { get; set; }
    // مربوط به تبلیغات 
    public long? AdvertisementId { get; set; }  // مرجع تبلیغ (nullable برای امکان عدم وجود تبلیغ)
    public virtual Advertisement Advertisement { get; set; }
    public TimeSpan StartOffset { get; set; }
    public TimeSpan EndOffset { get; set; }
    public DateTimeOffset ScheduledStartTime { get; set; } // زمان شروع در کنداکتور
    public bool IsAdvertisement { get; set; } // آیا این بخش تبلیغ است؟
    public bool IsLiveStream { get; set; }   // آیا این بخش پخش زنده است؟
    public bool IsPaused { get; set; } // آیا این بخش نیاز به توقف پخش دارد؟
    public bool IsCompleted { get; set; } // آیا این بخش تمام شده است؟
    public ScheduleStatus ScheduleStatus{ get; set; }
}
