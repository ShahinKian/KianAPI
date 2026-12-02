using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.CompanySchedules.Commands;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.CompanySchedules.CommandHandlers;

public class CreateCompanyScheduleCommandHandler : 
IRequestHandler<CreateCompanyScheduleCommand, Result>
{
    private readonly ICompanyScheduleService _scheduleService;
    private readonly IMapper _mapper;

    public CreateCompanyScheduleCommandHandler(ICompanyScheduleService scheduleService,IMapper mapper)
    {
        _scheduleService = scheduleService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(CreateCompanyScheduleCommand request, CancellationToken cancellationToken)
    {
        if (request.model is null) return Result.Failure(RadioErrors.ModelIsNUll(request.model));
        var mappedSchedule = _mapper.Map<CompanySchedule>(request.model);
        await _scheduleService.AddAsync(mappedSchedule);

        return Result.Success();
    }
}
