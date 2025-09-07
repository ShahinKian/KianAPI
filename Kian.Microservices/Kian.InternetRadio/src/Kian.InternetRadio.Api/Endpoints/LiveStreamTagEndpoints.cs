using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.LiveSteamTags.Commands;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using MediatR;
using Kian.Core.Exceptions;
using Kian.InternetRadio.Business.LiveSteamTags.Query;

namespace Kian.InternetRadio.Api.Endpoints;

public class LiveStreamTagEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap=group.MapGroup("LiveStreamTag")
        .WithDisplayName("LiveStreamTag")
        .WithTags("LiveStreamTag")
        .MapToApiVersion(1)
        .DisableAntiforgery();


        groupMap.MapPost("/create",CreateLiveStreamTag).WithName("CreateLiveStreaTagm");
        groupMap.MapGet("/list/{liveStreamId}",ListLiveStreamTag).WithName("ListLiveStreaTagm");
    }


    private static async Task<IResult> CreateLiveStreamTag(IMediator mediator,
    AddLiveStreamTagViewModel model)
    {
        var createCommand=new LiveStreamTagCommand(model);
        var result=await mediator.Send(createCommand);

        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }
    
    
    private static async Task<IResult> ListLiveStreamTag(IMediator mediator,
    Guid liveStreamId)
    {
        var createQuery=new LiveStreamTagListQuery(liveStreamId);
        var result=await mediator.Send(createQuery);

        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }


}
