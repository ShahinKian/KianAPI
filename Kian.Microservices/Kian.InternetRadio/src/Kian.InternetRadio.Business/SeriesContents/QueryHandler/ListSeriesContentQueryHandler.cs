using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.SeriesContents.Models;
using Kian.InternetRadio.Business.SeriesContents.Query;
using Kian.InternetRadio.Business.SeriesContents.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.SeriesContents.QueryHandler;

public class ListSeriesContentQueryHandler : IRequestHandler<
ListSeriesContentQuery,
Result<PagedList<SeriesViewModel>>>
{
    private readonly ISeriesContentService _seriesContentService;
    private readonly IMapper _mapper;

    public ListSeriesContentQueryHandler(ISeriesContentService seriesContentService,IMapper mapper)
    {
        _seriesContentService = seriesContentService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<SeriesViewModel>>> Handle(ListSeriesContentQuery request,
    CancellationToken cancellationToken)
    {
        var query = _seriesContentService
        .GetAllQueryable()
        .OrderBy(x => x.Id)
        .ProjectTo<SeriesViewModel>(_mapper.ConfigurationProvider);

        var resultItems = await query.ToPagedListAsync<SeriesViewModel>(request.pageNumber, request.pageSize, cancellationToken);

        return Result<PagedList<SeriesViewModel>>.Success(resultItems);
    }
}
