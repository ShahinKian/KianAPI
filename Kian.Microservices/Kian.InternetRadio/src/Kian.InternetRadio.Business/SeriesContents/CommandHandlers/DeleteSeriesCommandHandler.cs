using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.SeriesContents.Commands;
using Kian.InternetRadio.Business.SeriesContents.Services;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.CommandHandlers;

public class DeleteSeriesCommandHandler : IRequestHandler<DeleteSeriesCommand, Result>
{
    private readonly ISeriesContentService _seriesContentService;

    public DeleteSeriesCommandHandler(ISeriesContentService seriesContentService)
    {
        _seriesContentService = seriesContentService;
    }

    public async Task<Result> Handle(DeleteSeriesCommand request, CancellationToken cancellationToken)
    {
        var findSeriesContent = await _seriesContentService.GetByPublicIdAsync(request.id);
        if (findSeriesContent is null) return Result.Failure(RadioErrors.FindRadio(nameof(request.id)));
        await _seriesContentService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
