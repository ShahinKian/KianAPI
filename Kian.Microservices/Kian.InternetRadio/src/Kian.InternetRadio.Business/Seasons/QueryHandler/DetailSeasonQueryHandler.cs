using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Seasons.Models;
using Kian.InternetRadio.Business.Seasons.Query;
using Kian.InternetRadio.Business.Seasons.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.QueryHandler;

public class DetailSeasonQueryHandler : 
IRequestHandler<DetailSeasonQuery, Result<SeasonViewModel>>
{
    private readonly ISeasonService _seasonService;
    private readonly IMapper _mapper;

    public DetailSeasonQueryHandler(ISeasonService seasonService,IMapper mapper)
    {
        _seasonService = seasonService;
        _mapper = mapper;
    }

    public async Task<Result<SeasonViewModel>> Handle(DetailSeasonQuery request, CancellationToken cancellationToken)
    {
        var findSeason = await _seasonService.GetByPublicIdAsync(request.publicId);
        var mappedResult = _mapper.Map<SeasonViewModel>(findSeason);

        return Result.Success(mappedResult);
    }
}
