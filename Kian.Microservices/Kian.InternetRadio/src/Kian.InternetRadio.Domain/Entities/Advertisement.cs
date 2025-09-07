using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;
/// <summary>
/// Represent Advertisement
/// </summary> 
public class Advertisement : BaseEntity, IActiveEntity, ISoftDeleteEntity
{
    /// <summary>
    /// نام تبلیغ کننده
    /// </summary>
    public string Advertiser { get; set; }
    /// <summary>
    /// محتوای تبلیغ
    /// </summary>
    public string Content { get; set; }
    /// <summary>
    /// مدت زمان 
    /// </summary>
    public TimeSpan Duration { get; set; }
    public DateOnly? ScheduledDate { get; set; }
    public TimeOnly? SuggestedStartTime { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set;}
    public virtual ICollection<AdvertisementInCompany> AdvertisementInCompanies { get; set; }
    public virtual ICollection<PlayedAdvertisement> PlayedAdvertisements { get; set; }
    public virtual ICollection<CompanySchedule> CompanySchedules { get; set; }

}
