using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.LiveStreams.Commands;
using Kian.InternetRadio.Business.LiveStreams.Services;
using MediatR;

namespace Kian.InternetRadio.Business.LiveStreams.CommandHandlers;

public record DeleteLiveStreamCommandHandler :
IRequestHandler<DeleteLiveStreamCommand, Result>
{
    private readonly ILiveStreamService _liveStreamService;

    public DeleteLiveStreamCommandHandler(ILiveStreamService liveStreamService)
    {
        _liveStreamService = liveStreamService;
    }

    public async Task<Result> Handle(DeleteLiveStreamCommand request, CancellationToken cancellationToken)
    {
        //check is exist live stream
        var findLiveStream=await _liveStreamService
        .GetByPublicIdAsync(request.id,cancellationToken);
        
        if(findLiveStream is null) return 
        Result.Failure(RadioErrors.FindLiveStream(request.id));

        await _liveStreamService.DeleteByPublicIdAsync(request.id);
        
        return Result.Success();
    }
}
