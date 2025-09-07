using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Exceptions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.ProgramInTags.Commands;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Business.ProgramInTags.Query;
using MediatR;

namespace Kian.InternetRadio.Api.Endpoints;

public class ProgramTagEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
            var groupMap=group.MapGroup("ProgramTag")
            .WithDisplayName("ProgramTag")
            .WithTags("ProgramTag")
            .MapToApiVersion(1)
            .DisableAntiforgery();


        groupMap.MapPost("/create",CreateProgramTag).WithName("CreateProgramTag");
        groupMap.MapGet("/list/{programId}",ListProgramTag).WithName("ListProgramTag");
    }


    #region Private Methods
    private static async Task<IResult> CreateProgramTag(IMediator mediator,
    AddProgramTagViewModel model)
    {
        var createCommand=new ProgramTagCommand(model);
        var result=await mediator.Send(createCommand);

        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }
        
    private static async Task<IResult> ListProgramTag(IMediator mediator,
    Guid programId)
    {
        var createQuery=new ProgramTagListQuery(programId);
        var result=await mediator.Send(createQuery);

        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
    #endregion
}
