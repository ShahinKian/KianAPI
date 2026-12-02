using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.Seasons.Commands;
using Kian.InternetRadio.Business.Seasons.Services;
using Kian.InternetRadio.Business.SeriesContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.CommandHandlers;

public class UpdateSeasonCommandHandler : IRequestHandler<UpdateSeasonCommand, Result>
{
    private readonly ISeasonService _seasonService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;
    private readonly ISeriesContentService _seriesContentService;

    public UpdateSeasonCommandHandler(
        ISeasonService seasonService,
        IMapper mapper,
        IFileUpladService fileUpladService,
        ISeriesContentService seriesContentService)
    {
        _seasonService = seasonService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
        _seriesContentService = seriesContentService;
    }

    public async Task<Result> Handle(UpdateSeasonCommand request, CancellationToken cancellationToken)
    {
        var findSeason = await _seasonService.GetByPublicIdAsync(request.model.PublicId);
        if (findSeason is null) return Result.Failure(VodErrors.FindSeason(request.model.PublicId));
        findSeason.SeriesContentId = await _seriesContentService.FindBaseId(request.model.SeriesContentId);
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.CoverImageFile, "Seasons");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                findSeason.CoverImage = resultUpload;
            }
        }else{
            request.model.CoverImage = findSeason.CoverImage;
        }

        _mapper.Map(request.model, findSeason);

        return Result.Success();
    }
}
