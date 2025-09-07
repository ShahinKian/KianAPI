using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Business.VodCenters.Query;
using Kian.InternetRadio.Business.VodCenters.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.VodCenters.QueryHandlers;

public class SelectListVodCenterQueryHandler : IRequestHandler<SelectListVodCenterQuery, Result<List<SelectListItemModel>>>
{
    private readonly IVodCenterService _vodCenterService;
    private readonly IMapper _mapper;

    public SelectListVodCenterQueryHandler(IVodCenterService vodCenterService,IMapper mapper)
    {
        _vodCenterService = vodCenterService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(SelectListVodCenterQuery request, CancellationToken cancellationToken)
    {
        var query =await _vodCenterService.GetAllQueryable()
        .OrderByDescending(x => x.Id)
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);
        return Result.Success(query);
    }
}
