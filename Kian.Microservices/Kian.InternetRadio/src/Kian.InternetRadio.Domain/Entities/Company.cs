using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;
/// <summary>
/// Represents Company
/// </summary>
public class Company : BaseEntity, IActiveEntity,
  ISoftDeleteEntity, IAuditableEntity
{
    public string Name { get; set; }
    public string Description { get; set; }
    public string Url { get; set; }
    public string Logo { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsActive { get; set; }
    // Null preserves existing customer access until explicitly configured by a platform administrator.
    public int? ModuleMask { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
    
    public virtual ICollection<CompanyUser> CompanyUsers { get; set; }
    public virtual ICollection<VodCenter> VodCenters { get; set; }
    public virtual ICollection<Program> Programs { get; set; }
    public virtual ICollection<LiveStream> LiveStreams { get; set; }
    public virtual ICollection<CompanySchedule> CompanySchedules { get; set; }
    public virtual ICollection<AdvertisementInCompany> AdvertisementInCompanies { get; set; }

}
