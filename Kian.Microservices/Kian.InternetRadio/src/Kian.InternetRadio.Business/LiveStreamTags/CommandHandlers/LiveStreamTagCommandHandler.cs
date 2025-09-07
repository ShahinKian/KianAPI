  using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.LiveSteamTags.Commands;
using Kian.InternetRadio.Business.LiveSteamTags.Services;
using Kian.InternetRadio.Business.LiveStreams.Services;
using Kian.InternetRadio.Business.Tags.Commands;
using Kian.InternetRadio.Business.Tags.Models;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.LiveSteamTags.CommandHandlers;
/// <summary>
/// Create program in tag
/// for color in tag used the this color code: #EE3B3B
/// </summary>
public record LiveStreamTagCommandHandler :
IRequestHandler<LiveStreamTagCommand, Result>
{
    private readonly ILiveStreamTagService _liveStreamTagService;
    private readonly ILiveStreamService _liveStreamService;
    private readonly IMediator _mediator;

    public LiveStreamTagCommandHandler(
        ILiveStreamTagService liveStreamTagService,
        ILiveStreamService liveStreamService,
        IMediator mediator)
    {
        _liveStreamTagService = liveStreamTagService;
        _liveStreamService = liveStreamService;
        _mediator = mediator;
    }

    public async Task<Result> Handle(LiveStreamTagCommand request, CancellationToken cancellationToken)
    {
        //check request is not null
        if (request.addModel is null) return Result.Failure(RadioErrors.ModelIsNUll(nameof(request.addModel)));

        //check is program exist
        var liveStream = await _liveStreamService.GetByIdAsync(request.addModel.LiveStreamId);
        if (liveStream is null) return Result.Failure(RadioErrors.FindLiveStream(request.addModel.LiveStreamId));

        //add tags
        foreach (var tagName in request.addModel.TagNames)
        {
            var tagModel = new AddTagViewModel
            {
                Name = tagName,
                Color = "#EE3B3B",
                
            };
            var tagResult = await _mediator.Send(new CreateTagCommand(tagModel));

            if (tagResult.IsSuccess)
            {
                //add assign tag to program
                var liveStreamInTag = new LiveStreamInTag
                {
                    LiveStreamId = request.addModel.LiveStreamId,
                    TagId = tagResult.Value
                    
                };
                await _liveStreamTagService.AddAsync(liveStreamInTag);
            }

        }

        return Result.Success();
    }
}
