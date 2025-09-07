using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.CompanySchedules.Query;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using MediatR;

namespace Kian.InternetRadio.Business.CompanySchedules.QueryHandler;

public class CheckTimeSlotQueryHandler : IRequestHandler<CheckTimeSlotQuery, Result<bool>>
{
    private readonly ICompanyScheduleService _scheduleService;

    public CheckTimeSlotQueryHandler(ICompanyScheduleService scheduleService)
    {
        _scheduleService = scheduleService;
    }

    public async Task<Result<bool>> Handle(CheckTimeSlotQuery request, CancellationToken cancellationToken)
    {
        if (request.model is null) return Result.Success<bool>(false);
        var resultCheck = await _scheduleService.IsTimeSlotAvailable(request.model);
        return Result.Success(resultCheck);
    }
}
