using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.SingleContents.Models;
using Kian.InternetRadio.Business.SingleContents.Query;
using Kian.InternetRadio.Business.SingleContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.QueryHandler;

public class DetailSingleContentQueryHandler : 
IRequestHandler<DetailSingleContentQuery, Result<SingleViewModel>>
{
    private readonly ISingleContentService _singleContentService;
    private readonly IMapper _mapper;

    public DetailSingleContentQueryHandler(ISingleContentService singleContentService,IMapper mapper)
    {
        _singleContentService = singleContentService;
        _mapper = mapper;
    }

    public async Task<Result<SingleViewModel>> Handle(DetailSingleContentQuery request, CancellationToken cancellationToken)
    {
        var findSingleContent = await _singleContentService.GetByPublicIdAsync(request.publicId);
        var mappedResult = _mapper.Map<SingleViewModel>(findSingleContent);

        return Result.Success(mappedResult);
    }
}
