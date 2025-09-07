using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.LiveStreams.Query;
using Kian.InternetRadio.Business.LiveStreams.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.LiveStreams.QueryHandler;

public record LiveStreamSelectQueryHandler :
IRequestHandler<LiveStreamSelectQuery, Result<List<SelectListItemModel>>>
{
    private readonly ILiveStreamService _liveStreamService;
    private readonly IMapper _mapper;


    public LiveStreamSelectQueryHandler(ILiveStreamService liveStreamService,
    IMapper mapper)
    {
        _liveStreamService = liveStreamService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(LiveStreamSelectQuery request,
     CancellationToken cancellationToken)
    {
        var resultItems=await _liveStreamService.GetAllQueryable()
        .OrderBy(x=>x.RealaseDate)
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);

        return Result.Success(resultItems);
    }
}
