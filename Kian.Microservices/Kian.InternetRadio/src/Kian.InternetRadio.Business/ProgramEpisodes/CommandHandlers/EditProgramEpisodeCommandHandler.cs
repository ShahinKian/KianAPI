using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.ProgramEpisodes.Commands;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramEpisodes.CommandHandlers;

public sealed record EditProgramEpisodeCommandHandler :
IRequestHandler<EditProgramEpisodeCommand, Result>
{
    private readonly IProgramEpisodeService _programEpisodeService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;

    public EditProgramEpisodeCommandHandler(
        IProgramEpisodeService programEpisodeService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _programEpisodeService = programEpisodeService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(EditProgramEpisodeCommand request, CancellationToken cancellationToken)
    {
        var findProgramEpisode = await _programEpisodeService.GetByPublicIdAsync(request.editModel.PublicId);
        if (findProgramEpisode is null) return Result.Failure(RadioErrors.FindProgramEpisode(request.editModel.PublicId));

        //check is exist poster has file
        if (request.editModel.PosterFile.HasFile())
        {
            var resultPoster = await _fileUpladService.FileUpload(request.editModel.PosterFile, "ProgramEpisodes");
            request.editModel.PosterFilePath = resultPoster;
        }

        _mapper.Map(request.editModel, findProgramEpisode);

        _programEpisodeService.Update(findProgramEpisode);

        return Result.Success();
    }
}
