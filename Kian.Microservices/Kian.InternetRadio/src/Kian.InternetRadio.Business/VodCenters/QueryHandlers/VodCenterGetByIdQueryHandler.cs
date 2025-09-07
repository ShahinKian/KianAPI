using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Business.VodCenters.Query;
using Kian.InternetRadio.Business.VodCenters.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.VodCenters.QueryHandlers;

public class VodCenterGetByIdQueryHandler :
IRequestHandler<VodCenterGetByIdQuery, Result<VodCenterViewModel>>
{
    private readonly IVodCenterService _vodCenterService;
    private readonly IMapper _mapper;

    public VodCenterGetByIdQueryHandler(IVodCenterService vodCenterService,IMapper mapper)
    {
        _vodCenterService = vodCenterService;
        _mapper = mapper;
    }

    public async Task<Result<VodCenterViewModel>> Handle(VodCenterGetByIdQuery request, CancellationToken cancellationToken)
    {
        var findVodCenter = await _vodCenterService.GetByPublicIdAsync(request.id);
        if (findVodCenter == null) return Result.Failure<VodCenterViewModel>(RadioErrors.ModelIsNUll(nameof(findVodCenter)));

        var resultQuery = await _vodCenterService.GetAllQueryable()
        .Include(x => x.Company)
        .ProjectTo<VodCenterViewModel>(_mapper.ConfigurationProvider)
        .FirstOrDefaultAsync(x => x.PublicId == request.id);
        return Result.Success(resultQuery);
    }
}
