using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.SingleContents.Commands;
using Kian.InternetRadio.Business.SingleContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.CommandHandlers;

public class DeleteSingleCommandHandler : IRequestHandler<DeleteSingleCommand, Result>
{
    private readonly ISingleContentService _singleContentService;

    public DeleteSingleCommandHandler(ISingleContentService singleContentService)
    {
        _singleContentService = singleContentService;
    }

    public async Task<Result> Handle(DeleteSingleCommand request, CancellationToken cancellationToken)
    {
        var findSingleContent = await _singleContentService.GetByPublicIdAsync(request.id);
        if (findSingleContent is null) return Result.Failure(RadioErrors.FindRadio(nameof(request.id)));
        await _singleContentService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
