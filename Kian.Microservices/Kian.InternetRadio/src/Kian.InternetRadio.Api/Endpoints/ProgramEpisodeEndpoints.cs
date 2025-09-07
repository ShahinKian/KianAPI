using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Exceptions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.LiveStreams.Commands;
using Kian.InternetRadio.Business.ProgramEpisodes.CommandHandlers;
using Kian.InternetRadio.Business.ProgramEpisodes.Commands;
using Kian.InternetRadio.Business.ProgramEpisodes.Models;
using Kian.InternetRadio.Business.ProgramEpisodes.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public class ProgramEpisodeEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap=group.MapGroup("ProgramEpisode")
        .WithDisplayName("ProgramEpisode")
        .WithTags("ProgramEpisode")
        .MapToApiVersion(1)
        .DisableAntiforgery();


        groupMap.MapPost("/create",CreateProgramEpisode).WithName("CreateProgramEpisode");
        groupMap.MapPut("/edit/{id}",EditProgramEpisode).WithName("EditProgramEpisode");
        groupMap.MapDelete("/delete/{id}",DeleteProgramEpisode).WithName("DeleteProgramEpisode");
        groupMap.MapGet("/list/{programId}",ListProgramEpisode).WithName("ListProgramEpisode");
        groupMap.MapGet("/select/{programId}",SelectProgramEpisode).WithName("SelectProgramEpisode");
        
    }

    #region Private Methods
    private static async Task<IResult> CreateProgramEpisode(
        IMediator mediator,
        [FromForm] AddProgramEpisodeViewModel model)
    {
        var createCommand = new CreateProgramEpisodeCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> EditProgramEpisode(
        IMediator mediator,
        Guid id,
        [FromForm] EditProgramEpisodeViewModel model)
    {
        model.PublicId = id;
        var editCommand = new EditProgramEpisodeCommand(model);
        var result = await mediator.Send(editCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult(); 
    }

    private static async Task<IResult> DeleteProgramEpisode(
    IMediator mediator,
    Guid id)
    {
        var deleteCommand = new DeleteProgramEpisodeCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> ListProgramEpisode(
    IMediator mediator,
    Guid programId)
    {
        var listQuery = new ProgramEpisodListQuery(programId);
        var result = await mediator.Send(listQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> SelectProgramEpisode(
    IMediator mediator,
    Guid programId)
    {
        var selectQuery = new ProgramEpisodSelectQuery(programId);
        var result = await mediator.Send(selectQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
    #endregion
}
