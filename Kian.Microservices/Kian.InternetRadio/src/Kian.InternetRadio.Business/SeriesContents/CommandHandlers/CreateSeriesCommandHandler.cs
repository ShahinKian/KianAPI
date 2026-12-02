using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.SeriesContents.Commands;
using Kian.InternetRadio.Business.SeriesContents.Services;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.CommandHandlers;

public class CreateSeriesCommandHandler : IRequestHandler<CreateSeriesCommand, Result>
{
    private readonly ISeriesContentService _seriesContentService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly IVodCenterService _vodCenterService;

    public CreateSeriesCommandHandler(
    ISeriesContentService seriesContentService,
    IMapper mapper,
    IFileUpladService fileUploadService,
    IVodCenterService vodCenterService)
    {
        _seriesContentService = seriesContentService;
        _mapper = mapper;
        _fileUploadService = fileUploadService;
        _vodCenterService = vodCenterService;
    }

    public async Task<Result> Handle(CreateSeriesCommand request, CancellationToken cancellationToken)
    {
        var vodCenterId = await _vodCenterService.FindBaseId(request.model.VodCenterId);
        var mappedSeriesContent = _mapper.Map<SeriesContent>(request.model);
        mappedSeriesContent.VodCenterId = vodCenterId;
        mappedSeriesContent.ContentType = ContentType.Series;
        mappedSeriesContent.UploadDate = DateTimeOffset.UtcNow;
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.CoverImageFile, "SeriesContents");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                mappedSeriesContent.CoverImage = resultUpload;
            }
        }
        await _seriesContentService.AddAsync(mappedSeriesContent, cancellationToken);

        return Result.Success();
    }
}
