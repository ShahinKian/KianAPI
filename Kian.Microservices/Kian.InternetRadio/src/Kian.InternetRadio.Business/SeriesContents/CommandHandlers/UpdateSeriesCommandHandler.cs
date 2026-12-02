using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.SeriesContents.Commands;
using Kian.InternetRadio.Business.SeriesContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.CommandHandlers;

public class UpdateSeriesCommandHandler : IRequestHandler<UpdateSeriesCommand, Result>
{
    private readonly ISeriesContentService _seriesContentService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;

    public UpdateSeriesCommandHandler(
        ISeriesContentService seriesContentService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _seriesContentService = seriesContentService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(UpdateSeriesCommand request, CancellationToken cancellationToken)
    {
        var findSeriesContent = await _seriesContentService.GetByPublicIdAsync(request.model.PublicId);
        if (findSeriesContent is null) return Result.Failure(VodErrors.FindSeriesContent(request.model.PublicId));
        
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.CoverImageFile, "SeriesContents");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                findSeriesContent.CoverImage = resultUpload;
            }
        }else{
            request.model.CoverImage = findSeriesContent.CoverImage;
        }

        _mapper.Map(request.model, findSeriesContent);

        return Result.Success();
    }
}
