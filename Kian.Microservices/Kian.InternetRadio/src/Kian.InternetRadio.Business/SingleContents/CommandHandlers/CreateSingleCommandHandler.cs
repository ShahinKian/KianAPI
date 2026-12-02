using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.SingleContents.Commands;
using Kian.InternetRadio.Business.SingleContents.Services;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.CommandHandlers;

public class CreateSingleCommandHandler : IRequestHandler<CreateSingleCommand, Result>
{
    private readonly ISingleContentService _singleContentService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUploadService;
    private readonly IVodCenterService _vodCenterService;

    public CreateSingleCommandHandler(
    ISingleContentService singleContentService,
    IMapper mapper,
    IFileUpladService fileUploadService,
    IVodCenterService vodCenterService)
    {
        _singleContentService = singleContentService;
        _mapper = mapper;
        _fileUploadService = fileUploadService;
        _vodCenterService = vodCenterService;
    }

    public async Task<Result> Handle(CreateSingleCommand request, CancellationToken cancellationToken)
    {
        var vodCenterId = await _vodCenterService.FindBaseId(request.model.VodCenterId);
        var mappedSingleContent = _mapper.Map<SingleContent>(request.model);
        mappedSingleContent.VodCenterId = vodCenterId;
        mappedSingleContent.ContentType = ContentType.Single;
        mappedSingleContent.UploadDate = DateTimeOffset.UtcNow;
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUploadService.FileUpload(request.model.CoverImageFile, "SingleContents");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                mappedSingleContent.CoverImage = resultUpload;
            }
        }
        await _singleContentService.AddAsync(mappedSingleContent, cancellationToken);

        return Result.Success();
    }
}
