using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.CompanySchedules.Services;

public class CompanyScheduleService : EntityRepository<CompanySchedule>, ICompanyScheduleService
{
    public CompanyScheduleService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }

    public async Task<bool> IsTimeSlotAvailable(CheckDateViewModel model)
    {
        return !await _entity.AnyAsync(x =>
        x.CompanyId==model.CompanyId &&
        x.BroadcastDate == model.RequestBrodcastDate &&
        x.StartTime < model.EndTimeRequest &&
        x.EndTime > model.StartTimeRequest);
    }
}
