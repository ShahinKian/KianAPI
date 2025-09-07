using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Advertisements.Models;
using Kian.InternetRadio.Business.Advertisements.Query;
using Kian.InternetRadio.Business.Advertisements.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Advertisements.QueryHandler;

public class ListAdvertisementQueryHandler : IRequestHandler<ListAdvertisementQuery, Result<PagedList<AdvertisementViewModel>>>
{
    private readonly IAdvertisementService _advertisementService;
    private readonly IMapper _mapper;

    public ListAdvertisementQueryHandler(
        IAdvertisementService advertisementService,
        IMapper mapper)
    {
        _advertisementService = advertisementService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<AdvertisementViewModel>>> Handle(ListAdvertisementQuery request, CancellationToken cancellationToken)
    {
        var query = _advertisementService.GetAllQueryable().OrderByDescending(x=>x.Id)
        .ProjectTo<AdvertisementViewModel>(_mapper.ConfigurationProvider);
        var pagedQuery = await query.ToPagedListAsync(request.pageNumber, request.pageSize, cancellationToken);
        return Result.Success(pagedQuery);
    }
}
