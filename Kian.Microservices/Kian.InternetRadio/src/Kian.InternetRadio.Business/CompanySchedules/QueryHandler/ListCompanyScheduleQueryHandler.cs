using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Mapster;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Business.CompanySchedules.Query;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using MediatR;

namespace Kian.InternetRadio.Business.CompanySchedules.QueryHandler;

public class ListCompanyScheduleQueryHandler : IRequestHandler<ListCompanyScheduleQuery, Result<PagedList<CompanyScheduleViewModel>>>
{
    private readonly ICompanyScheduleService _scheduleService;
    private readonly IMapper _mapper;

    public ListCompanyScheduleQueryHandler(ICompanyScheduleService scheduleService,IMapper mapper)
    {
        _scheduleService = scheduleService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<CompanyScheduleViewModel>>> Handle(ListCompanyScheduleQuery request, CancellationToken cancellationToken)
    {
        var resultList = _scheduleService.GetAllQueryable()
        .OrderBy(x => x.BroadcastDate)
        .ThenBy(x => x.StartTime)
        .ProjectToType<CompanyScheduleViewModel>(_mapper.Config);

        var pagedQuery = await resultList.ToPagedListAsync(request.searchModel.PageNumber, request.searchModel.PageSize, cancellationToken);

        return Result.Success(pagedQuery);
    }
}
