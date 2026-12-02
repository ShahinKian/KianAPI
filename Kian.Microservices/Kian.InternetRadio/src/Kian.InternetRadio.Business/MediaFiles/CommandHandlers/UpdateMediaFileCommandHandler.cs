using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.Episodes.Services;
using Kian.InternetRadio.Business.MediaFiles.Commands;
using Kian.InternetRadio.Business.MediaFiles.Services;
using Kian.InternetRadio.Business.SingleContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.CommandHandlers;

public class UpdateMediaFileCommandHandler : IRequestHandler<UpdateMediaFileCommand, Result>
{
    private readonly IMediaFileService _mediaFileService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly ISingleContentService _singleContentService;
    private readonly IEpisodeService _episodeService;

    public UpdateMediaFileCommandHandler(
        IMediaFileService mediaFileService,
        IMapper mapper,
        IFileUpladService fileUploadService,
        ISingleContentService singleContentService,
        IEpisodeService episodeService)
    {
        _mediaFileService = mediaFileService;
        _mapper = mapper;
        _fileUploadService = fileUploadService;
        _singleContentService = singleContentService;
        _episodeService = episodeService;
    }

    public async Task<Result> Handle(UpdateMediaFileCommand request, CancellationToken cancellationToken)
    {
        var findMediaFile = await _mediaFileService.GetByPublicIdAsync(request.model.PublicId);
        if (findMediaFile is null) return Result.Failure(VodErrors.FindMediaFile(request.model.PublicId));
        
        if (request.model.SingleContentId.HasValue)
        {
            findMediaFile.SingleContentId = await _singleContentService.FindBaseId(request.model.SingleContentId.Value);
        }
        
        if (request.model.EpisodeId.HasValue)
        {
            findMediaFile.EpisodeId = await _episodeService.FindBaseId(request.model.EpisodeId.Value);
        }

        //upload image cover
        if (request.model.MediaFile != null && request.model.MediaFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.MediaFile, "MediaFiles");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                findMediaFile.FilePath = resultUpload;
            }
        }
        else
        {
            request.model.FilePath = findMediaFile.FilePath;
        }

        _mapper.Map(request.model, findMediaFile);

        return Result.Success();
    }
}
