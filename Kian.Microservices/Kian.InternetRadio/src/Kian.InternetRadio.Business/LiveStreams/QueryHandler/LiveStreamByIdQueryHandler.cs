using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.LiveStreams.Models;
using Kian.InternetRadio.Business.LiveStreams.Query;
using Kian.InternetRadio.Business.LiveStreams.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.LiveStreams.QueryHandler;

public record LiveStreamByIdQueryHandler :
IRequestHandler<LiveStreamByIdQuery, Result<LiveStreamViewModel>>
{
    private readonly ILiveStreamService _liveStreamService;
    private readonly IMapper _mapper;

    public LiveStreamByIdQueryHandler(ILiveStreamService liveStreamService,IMapper mapper)
    {
        _liveStreamService = liveStreamService;
        _mapper = mapper;
    }

    public async Task<Result<LiveStreamViewModel>> Handle(LiveStreamByIdQuery request, CancellationToken cancellationToken)
    {
        var selectedLiveStream = await _liveStreamService.GetAllQueryable()
        .Include(x=>x.Company)
        .FirstOrDefaultAsync(x=>x.PublicId==request.liveStreamId);
        var resutSelectedLiveStream=_mapper.Map<LiveStreamViewModel>(selectedLiveStream);
        return Result.Success(resutSelectedLiveStream);
    }
}
