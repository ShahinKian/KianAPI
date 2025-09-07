using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.MediaFiles.Models;
using Kian.InternetRadio.Business.MediaFiles.Query;
using Kian.InternetRadio.Business.MediaFiles.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.MediaFileContents.QueryHandler;

public class ListMediaFileQueryHandler : IRequestHandler<
ListMediaFileQuery,
Result<PagedList<MediaFileViewModel>>>
{
    private readonly IMediaFileService _mediaFileService;
    private readonly IMapper _mapper;

    public ListMediaFileQueryHandler(
        IMediaFileService mediaFileService,
        IMapper mapper)
    {
        _mediaFileService = mediaFileService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<MediaFileViewModel>>> Handle(ListMediaFileQuery request,
    CancellationToken cancellationToken)
    {
        var query = _mediaFileService
        .GetAllQueryable()
        .OrderBy(x => x.Id)
        .ProjectTo<MediaFileViewModel>(_mapper.ConfigurationProvider);

        var resultItems = await query.ToPagedListAsync<MediaFileViewModel>(request.pageNumber, request.pageSize, cancellationToken);

        return Result<PagedList<MediaFileViewModel>>.Success(resultItems);
    }
}
