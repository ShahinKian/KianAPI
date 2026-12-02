using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.SingleContents.Commands;
using Kian.InternetRadio.Business.SingleContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.CommandHandlers;

public class UpdateSingleCommandHandler : IRequestHandler<UpdateSingleCommand, Result>
{
    private readonly ISingleContentService _singleContentService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;

    public UpdateSingleCommandHandler(
        ISingleContentService singleContentService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _singleContentService = singleContentService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(UpdateSingleCommand request, CancellationToken cancellationToken)
    {
        var findSingleContent = await _singleContentService.GetByPublicIdAsync(request.model.PublicId);
        if (findSingleContent is null) return Result.Failure(VodErrors.FindSingleContent(request.model.PublicId));
        
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.CoverImageFile, "SingleContents");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                findSingleContent.CoverImage = resultUpload;
            }
        }else{
            request.model.CoverImage = findSingleContent.CoverImage;
        }

        _mapper.Map(request.model, findSingleContent);

        return Result.Success();
    }
}
