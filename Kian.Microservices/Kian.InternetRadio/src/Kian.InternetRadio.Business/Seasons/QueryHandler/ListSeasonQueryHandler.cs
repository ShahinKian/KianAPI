using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Seasons.Models;
using Kian.InternetRadio.Business.Seasons.Query;
using Kian.InternetRadio.Business.Seasons.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.SeasonContents.QueryHandler;

public class ListSeasonQueryHandler : IRequestHandler<
ListSeasonQuery,
Result<PagedList<SeasonViewModel>>>
{
    private readonly ISeasonService _seasonService;
    private readonly IMapper _mapper;

    public ListSeasonQueryHandler(ISeasonService seasonService,IMapper mapper)
    {
        _seasonService = seasonService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<SeasonViewModel>>> Handle(ListSeasonQuery request,
    CancellationToken cancellationToken)
    {
        var query = _seasonService
        .GetAllQueryable()
        .OrderBy(x => x.Id)
        .ProjectTo<SeasonViewModel>(_mapper.ConfigurationProvider);

        var resultItems = await query.ToPagedListAsync<SeasonViewModel>(request.pageNumber, request.pageSize, cancellationToken);

        return Result<PagedList<SeasonViewModel>>.Success(resultItems);
    }
}
