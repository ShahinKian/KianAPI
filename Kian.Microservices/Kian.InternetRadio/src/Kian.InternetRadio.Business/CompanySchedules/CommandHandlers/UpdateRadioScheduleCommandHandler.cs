using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using DNTPersianUtils.Core;
using Kian.Core;
using Kian.InternetRadio.Business.CompanySchedules.Commands;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using MediatR;

namespace Kian.InternetRadio.Business.CompanySchedules.CommandHandlers;

public class UpdateCompanyScheduleCommandHandler :
IRequestHandler<UpdateCompanyScheduleCommand, Result>
{
    private readonly ICompanyScheduleService _scheduleService;
    private readonly IMapper _mapper;

    public UpdateCompanyScheduleCommandHandler(ICompanyScheduleService scheduleService,IMapper mapper)
    {
        _scheduleService = scheduleService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(UpdateCompanyScheduleCommand request, CancellationToken cancellationToken)
    {
        var findSchedule = await _scheduleService.GetByIdAsync(request.model.Id);
        if (findSchedule is null) return Result.Failure(RadioErrors.ModelIsNUll(findSchedule));

        _mapper.Map(request.model, findSchedule);
        return Result.Success();
    }
}
