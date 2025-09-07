using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public enum ScheduleStatus 
{
    Draft = 0,         // پیش‌نویس، هنوز نهایی نشده
    Scheduled = 1,     // زمان‌بندی‌شده و آماده پخش
    InProgress = 2,    // در حال پخش (Live)
    Completed = 3,     // پخش تمام شده
    Canceled = 4,      // برنامه لغو شده
    Failed = 5         // شکست در پخش (مثلاً خطا در فایل یا اتصال)
}
