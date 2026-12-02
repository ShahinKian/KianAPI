using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Episodes.Models;
using Kian.InternetRadio.Business.Episodes.Query;
using Kian.InternetRadio.Business.Episodes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.QueryHandler;

public class DetailEpisodeQueryHandler : 
IRequestHandler<DetailEpisodeQuery, Result<EpisodeViewModel>>
{
    private readonly IEpisodeService _episodeService;
    private readonly IMapper _mapper;

    public DetailEpisodeQueryHandler(IEpisodeService episodeService,IMapper mapper)
    {
        _episodeService = episodeService;
        _mapper = mapper;
    }

    public async Task<Result<EpisodeViewModel>> Handle(DetailEpisodeQuery request, CancellationToken cancellationToken)
    {
        var findEpisode = await _episodeService.GetByPublicIdAsync(request.publicId);
        var mappedResult = _mapper.Map<EpisodeViewModel>(findEpisode);

        return Result.Success(mappedResult);
    }
}
