using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.LiveSteamTags.Commands;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Business.LiveSteamTags.Query;
using Kian.InternetRadio.Business.LiveSteamTags.Services;
using Kian.InternetRadio.Business.LiveStreams.Services;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Business.ProgramInTags.Query;
using Kian.InternetRadio.Business.ProgramInTags.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.LiveSteamTags.QueryHandler;

public record LiveStreamTagListQueryHandler :
IRequestHandler<LiveStreamTagListQuery, Result<List<LiveStreamTagViewModel>>>
{
    private readonly ILiveStreamTagService _liveStreamTagService;
    private readonly ILiveStreamService _liveStreamService;
    private readonly IMapper _mapper;

    public LiveStreamTagListQueryHandler(ILiveStreamTagService liveStreamTagService,ILiveStreamService liveStreamService,IMapper mapper)
    {
        _liveStreamTagService = liveStreamTagService;
        _liveStreamService = liveStreamService;
        _mapper = mapper;
    }

    public async Task<Result<List<LiveStreamTagViewModel>>> Handle(LiveStreamTagListQuery request, CancellationToken cancellationToken)
    {
        var findLiveStreamId = await _liveStreamService.FindBaseId(request.liveStreamId);
        var programTagItems=_liveStreamTagService.GetAllQueryable()
        .Where(x=>x.LiveStreamId==findLiveStreamId).AsQueryable();

        var resultProgramTag=await programTagItems
        .ProjectTo<LiveStreamTagViewModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);

        return Result.Success(resultProgramTag);
    }
}
