using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Episodes.Commands;
using Kian.InternetRadio.Business.Episodes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.CommandHandlers;

public class DeleteEpisodeCommandHandler : IRequestHandler<DeleteEpisodeCommand, Result>
{
    private readonly IEpisodeService _episodeService;

    public DeleteEpisodeCommandHandler(IEpisodeService episodeService)
    {
        _episodeService = episodeService;
    }

    public async Task<Result> Handle(DeleteEpisodeCommand request, CancellationToken cancellationToken)
    {
        var findEpisode = await _episodeService.GetByPublicIdAsync(request.id);
        if (findEpisode is null) return Result.Failure(RadioErrors.FindRadio(nameof(request.id)));
        await _episodeService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
