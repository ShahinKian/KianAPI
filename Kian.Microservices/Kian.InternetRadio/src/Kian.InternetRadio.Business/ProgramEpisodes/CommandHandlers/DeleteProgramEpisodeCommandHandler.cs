using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramEpisodes.Commands;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramEpisodes.CommandHandlers;

public record DeleteProgramEpisodeCommandHandler :
IRequestHandler<DeleteProgramEpisodeCommand, Result>
{
    private readonly IProgramEpisodeService _programEpisodeService;

    public DeleteProgramEpisodeCommandHandler(
        IProgramEpisodeService programEpisodeService)
    {
        _programEpisodeService = programEpisodeService;
    }

    public async Task<Result> Handle(DeleteProgramEpisodeCommand request, CancellationToken cancellationToken)
    {
        //find programEpisod by Id
        var programEpisode=await _programEpisodeService
        .GetByPublicIdAsync(request.id,cancellationToken);

        if(programEpisode is null) return 
        Result.Failure(RadioErrors.FindProgramEpisode(request.id));

        await _programEpisodeService
        .DeleteByPublicIdAsync(request.id,cancellationToken);

        return Result.Success();
    }
}
