using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using MediatR;

namespace Kian.InternetRadio.Business.CompanySchedules.Query;

public record ListCompanyScheduleQuery(CompanyScheduleSearchViewModel searchModel):
IRequest<Result<PagedList<CompanyScheduleViewModel>>>
{
   
}
