using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Seasons.Commands;
using Kian.InternetRadio.Business.Seasons.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.CommandHandlers;

public class DeleteSeasonCommandHandler : IRequestHandler<DeleteSeasonCommand, Result>
{
    private readonly ISeasonService _seasonService;

    public DeleteSeasonCommandHandler(ISeasonService seasonService)
    {
        _seasonService = seasonService;
    }

    public async Task<Result> Handle(DeleteSeasonCommand request, CancellationToken cancellationToken)
    {
        var findSeason = await _seasonService.GetByPublicIdAsync(request.id);
        if (findSeason is null) return Result.Failure(RadioErrors.FindRadio(nameof(request.id)));
        await _seasonService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
