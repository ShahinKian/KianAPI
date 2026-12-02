using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.CompanySchedules.Mapping;

public class CompanyScheduleProfile : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddCompanyScheduleViewModel, CompanySchedule>();
    }
}
