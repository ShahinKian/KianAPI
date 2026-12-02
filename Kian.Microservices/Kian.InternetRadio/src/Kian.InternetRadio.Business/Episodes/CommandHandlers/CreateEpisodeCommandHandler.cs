using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Episodes.Commands;
using Kian.InternetRadio.Business.Episodes.Services;
using Kian.InternetRadio.Business.Seasons.Services;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.CommandHandlers;

public class CreateEpisodeCommandHandler : IRequestHandler<CreateEpisodeCommand, Result>
{
    private readonly IEpisodeService _episodesService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly ISeasonService _seasonService;

    public CreateEpisodeCommandHandler(
    IEpisodeService episodesService,
    IMapper mapper,
    IFileUpladService fileUploadService,
    ISeasonService seasonService)
    {
        _episodesService = episodesService;
        _mapper = mapper;
        _fileUploadService = fileUploadService;
        _seasonService = seasonService;
    }

    public async Task<Result> Handle(CreateEpisodeCommand request, CancellationToken cancellationToken)
    {
        var mappedEpisode = _mapper.Map<Episode>(request.model);
        if (request.model.SeasonId.HasValue)
        {
           mappedEpisode.SeasonId = await _seasonService.FindBaseId(request.model.SeasonId.Value);
        }
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.CoverImageFile, "Episodes");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                mappedEpisode.CoverImage = resultUpload;
            }
        }
        await _episodesService.AddAsync(mappedEpisode, cancellationToken);

        return Result.Success();
    }
}
