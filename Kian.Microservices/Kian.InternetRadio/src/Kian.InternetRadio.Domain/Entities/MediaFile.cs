using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;


public class MediaFile : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    public string FileName { get; set; }
    public string FilePath { get; set; }
    public FileType FileType { get; set; } // ویدیو، صدا، زیرنویس و...
    public MediaFormat Format { get; set; } // mp4, mkv, mp3 و...
    public long FileSize { get; set; } // حجم فایل به بایت
    public TimeSpan Duration { get; set; }
    public int? Bitrate { get; set; } // نرخ بیت برای فایل‌های صوتی/تصویری
    public string Resolution { get; set; } // برای ویدیوها مثلا 1920x1080
    public bool IsMainFile { get; set; } // آیا فایل اصلی است یا نسخه جایگزین
    public long? SingleContentId { get; set; }
    public virtual SingleContent SingleContent { get; set; }

    public long? EpisodeId { get; set; }
    public virtual Episode Episode { get; set; }

    // محاسبه حجم به مگابایت
    public double FileSizeInMB => FileSize / (1024.0 * 1024.0);
    public string StorageProvider { get; set; } // محل ذخیره سازی (مثلا Local, S3, Azure Blob)
    public string Checksum { get; set; } // برای بررسی یکپارچگی فایل
    public int Order { get; set; }
    public Language Language { get; set; } // "fa", "en", ...
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
}

