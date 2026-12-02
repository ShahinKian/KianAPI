using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.Episodes.Commands;
using Kian.InternetRadio.Business.Episodes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.CommandHandlers;

public class UpdateEpisodeCommandHandler : IRequestHandler<UpdateEpisodeCommand, Result>
{
    private readonly IEpisodeService _episodeService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;

    public UpdateEpisodeCommandHandler(
        IEpisodeService episodeService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _episodeService = episodeService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(UpdateEpisodeCommand request, CancellationToken cancellationToken)
    {
        var findEpisode = await _episodeService.GetByPublicIdAsync(request.model.PublicId);
        if (findEpisode is null) return Result.Failure(VodErrors.FindEpisode(request.model.PublicId));
        
        //upload image cover
        if (request.model.CoverImageFile != null && request.model.CoverImageFile.Length > 0)
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.CoverImageFile, "Episodes");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                findEpisode.CoverImage = resultUpload;
            }
        }else{
            request.model.CoverImagePath = findEpisode.CoverImage;
        }

        _mapper.Map(request.model, findEpisode);

        return Result.Success();
    }
}
