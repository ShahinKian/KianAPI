using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.SeriesContents.Models;
using Kian.InternetRadio.Business.SeriesContents.Query;
using Kian.InternetRadio.Business.SeriesContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.QueryHandler;

public class DetailSeriesContentQueryHandler : 
IRequestHandler<DetailSeriesContentQuery, Result<SeriesViewModel>>
{
    private readonly ISeriesContentService _seriesContentService;
    private readonly IMapper _mapper;

    public DetailSeriesContentQueryHandler(ISeriesContentService seriesContentService,IMapper mapper)
    {
        _seriesContentService = seriesContentService;
        _mapper = mapper;
    }

    public async Task<Result<SeriesViewModel>> Handle(DetailSeriesContentQuery request, CancellationToken cancellationToken)
    {
        var findSeriesContent = await _seriesContentService.GetByPublicIdAsync(request.publicId);
        var mappedResult = _mapper.Map<SeriesViewModel>(findSeriesContent);

        return Result.Success(mappedResult);
    }
}
