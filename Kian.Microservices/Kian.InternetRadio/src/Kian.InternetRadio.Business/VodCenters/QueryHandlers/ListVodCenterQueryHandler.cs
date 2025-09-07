using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Business.VodCenters.Query;
using Kian.InternetRadio.Business.VodCenters.Services;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.QueryHandlers;

public class ListVodCenterQueryHandler : IRequestHandler<ListVodCenterQuery, Result<PagedList<VodCenterViewModel>>>
{
    private readonly IVodCenterService _vodCenterService;
    private readonly IMapper _mapper;

    public ListVodCenterQueryHandler(IVodCenterService vodCenterService,IMapper mapper)
    {
        _vodCenterService = vodCenterService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<VodCenterViewModel>>> Handle(ListVodCenterQuery request, CancellationToken cancellationToken)
    {
        var query=_vodCenterService.GetAllQueryable()
        .OrderByDescending(x=>x.Id)
        .ProjectTo<VodCenterViewModel>(_mapper.ConfigurationProvider);
        var pagedQuery = await query.ToPagedListAsync(request.pageNumber, request.pageSize, cancellationToken);
        return Result.Success(pagedQuery);
    }
}
