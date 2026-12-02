using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Episodes.Services;
using Kian.InternetRadio.Business.MediaFiles.Commands;
using Kian.InternetRadio.Business.MediaFiles.Services;
using Kian.InternetRadio.Business.SingleContents.Services;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.CommandHandlers;

public class CreateMediaFileCommandHandler : IRequestHandler<CreateMediaFileCommand, Result>
{
    private readonly IMediaFileService _mediaFileService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly ISingleContentService _singleContentService;
    private readonly IEpisodeService _episodeService;

    public CreateMediaFileCommandHandler(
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

    public async Task<Result> Handle(CreateMediaFileCommand request, CancellationToken cancellationToken)
    {
        var mappedMediaFile = _mapper.Map<MediaFile>(request.model);
        if (request.model.SingleContentId.HasValue)
        {
            mappedMediaFile.SingleContentId = await _singleContentService.FindBaseId(request.model.SingleContentId.Value);
        }
        
        if (request.model.EpisodeId.HasValue)
        {
            mappedMediaFile.EpisodeId = await _episodeService.FindBaseId(request.model.EpisodeId.Value);
        }
        
        //upload image cover
        if (request.model.MediaFile != null && request.model.MediaFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.MediaFile, "MediaFiles");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                mappedMediaFile.FilePath = resultUpload;
            }
        }
        await _mediaFileService.AddAsync(mappedMediaFile, cancellationToken);

        return Result.Success();
    }
}
