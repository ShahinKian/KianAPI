using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.MediaFiles.Models;
using Kian.InternetRadio.Business.MediaFiles.Query;
using Kian.InternetRadio.Business.MediaFiles.Services;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.QueryHandler;

public class DetailMediaFileQueryHandler : 
IRequestHandler<DetailMediaFileQuery, Result<MediaFileViewModel>>
{
    private readonly IMediaFileService _mediaFileService;
    private readonly IMapper _mapper;

    public DetailMediaFileQueryHandler(IMediaFileService mediaFileService,IMapper mapper)
    {
        _mediaFileService = mediaFileService;
        _mapper = mapper;
    }

    public async Task<Result<MediaFileViewModel>> Handle(DetailMediaFileQuery request, CancellationToken cancellationToken)
    {
        var findMediaFile = await _mediaFileService.GetByPublicIdAsync(request.publicId);
        var mappedResult = _mapper.Map<MediaFileViewModel>(findMediaFile);

        return Result.Success(mappedResult);
    }
}
