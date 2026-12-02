using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Seasons.Commands;
using Kian.InternetRadio.Business.Seasons.Services;
using Kian.InternetRadio.Business.SeriesContents.Services;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.CommandHandlers;

public class CreateSeasonCommandHandler : IRequestHandler<CreateSeasonCommand, Result>
{
    private readonly ISeasonService _seasonService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly ISeriesContentService _seriesContentService;

    public CreateSeasonCommandHandler(
    ISeasonService seasonService,
    IMapper mapper,
    IFileUpladService fileUploadService,
    ISeriesContentService seriesContentService)
    {
        _seasonService = seasonService;
        _mapper = mapper;
        _fileUploadService = fileUploadService;
        _seriesContentService = seriesContentService;
    }

    public async Task<Result> Handle(CreateSeasonCommand request, CancellationToken cancellationToken)
    {
        var mappedSeason = _mapper.Map<Season>(request.model);
        mappedSeason.SeriesContentId = await _seriesContentService.FindBaseId(request.model.SeriesContentId);

        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.CoverImageFile, "SeasonContents");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                mappedSeason.CoverImage = resultUpload;
            }
        }

        await _seasonService.AddAsync(mappedSeason, cancellationToken);

        return Result.Success();
    }
}
