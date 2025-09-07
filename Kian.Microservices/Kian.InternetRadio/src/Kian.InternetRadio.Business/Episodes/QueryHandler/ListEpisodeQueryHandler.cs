using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Episodes.Models;
using Kian.InternetRadio.Business.Episodes.Query;
using Kian.InternetRadio.Business.Episodes.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Episodes.QueryHandler;

public class ListEpisodeQueryHandler : IRequestHandler<
ListEpisodeQuery,
Result<PagedList<EpisodeViewModel>>>
{
    private readonly IEpisodeService _episodeService;
    private readonly IMapper _mapper;

    public ListEpisodeQueryHandler(IEpisodeService episodeService,IMapper mapper)
    {
        _episodeService = episodeService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<EpisodeViewModel>>> Handle(ListEpisodeQuery request,
    CancellationToken cancellationToken)
    {
        var query = _episodeService
        .GetAllQueryable()
        .OrderBy(x => x.Id)
        .ProjectTo<EpisodeViewModel>(_mapper.ConfigurationProvider);

        var resultItems = await query.ToPagedListAsync<EpisodeViewModel>(request.pageNumber, request.pageSize, cancellationToken);

        return Result<PagedList<EpisodeViewModel>>.Success(resultItems);
    }
}
