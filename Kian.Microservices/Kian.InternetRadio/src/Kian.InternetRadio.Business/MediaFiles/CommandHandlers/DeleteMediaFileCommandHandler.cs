using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.MediaFiles.Commands;
using Kian.InternetRadio.Business.MediaFiles.Services;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.CommandHandlers;

public class DeleteMediaFileCommandHandler : IRequestHandler<DeleteMediaFileCommand, Result>
{
    private readonly IMediaFileService _mediaFileService;

    public DeleteMediaFileCommandHandler(IMediaFileService mediaFileService)
    {
        _mediaFileService = mediaFileService;
    }

    public async Task<Result> Handle(DeleteMediaFileCommand request, CancellationToken cancellationToken)
    {
        var findMediaFile= await _mediaFileService.GetByPublicIdAsync(request.id);
        if (findMediaFile is null) return Result.Failure(RadioErrors.FindRadio(nameof(request.id)));
        await _mediaFileService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
