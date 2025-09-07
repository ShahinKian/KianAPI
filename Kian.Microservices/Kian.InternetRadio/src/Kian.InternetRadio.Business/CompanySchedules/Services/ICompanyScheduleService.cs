using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.CompanySchedules.Services;

public interface ICompanyScheduleService:IEntityRepository<CompanySchedule>
{
    Task<bool> IsTimeSlotAvailable(CheckDateViewModel model);
}
