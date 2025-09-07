using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.SingleContents.Models;
using Kian.InternetRadio.Business.SingleContents.Query;
using Kian.InternetRadio.Business.SingleContents.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.SingleContents.QueryHandler;

public class ListSingleContentQueryHandler : IRequestHandler<
ListSingleContentQuery,
Result<PagedList<SingleViewModel>>>
{
    private readonly ISingleContentService _singleContentService;
    private readonly IMapper _mapper;

    public ListSingleContentQueryHandler(ISingleContentService singleContentService,IMapper mapper)
    {
        _singleContentService = singleContentService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<SingleViewModel>>> Handle(ListSingleContentQuery request,
    CancellationToken cancellationToken)
    {
        var query = _singleContentService
        .GetAllQueryable()
        .OrderBy(x => x.Id)
        .ProjectTo<SingleViewModel>(_mapper.ConfigurationProvider);

        var resultItems = await query.ToPagedListAsync<SingleViewModel>(request.pageNumber, request.pageSize, cancellationToken);

        return Result<PagedList<SingleViewModel>>.Success(resultItems);
    }
}
