using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Azure;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.LiveStreams.Models;
using Kian.InternetRadio.Business.LiveStreams.Query;
using Kian.InternetRadio.Business.LiveStreams.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.LiveStreams.QueryHandler;

public record LiveStreamListQueryHandler :
IRequestHandler<LiveStreamListQuery, Result<PagedList<LiveStreamViewModel>>>
{
    private readonly ILiveStreamService _liveStreamService;
    private readonly IMapper _mapper;


    public LiveStreamListQueryHandler(ILiveStreamService liveStreamService,
    IMapper mapper)
    {
        _liveStreamService = liveStreamService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<LiveStreamViewModel>>> Handle(LiveStreamListQuery request, CancellationToken cancellationToken)
    {

        var resultList= _liveStreamService.GetAllQueryable()
        .OrderBy(x=>x.RealaseDate)
        .ProjectTo<LiveStreamViewModel>(_mapper.ConfigurationProvider);
        var pagedQuery = await resultList.ToPagedListAsync(request.pageNumber, request.pageSize, cancellationToken);

        return Result.Success(pagedQuery);

    }
}
