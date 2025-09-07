using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Services.Endpoints;
using Kian.Core.Exceptions;
using Kian.InternetRadio.Business.ProgramTypes.Commands;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using Kian.InternetRadio.Business.ProgramTypes.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public sealed record ProgramTypeEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/ProgramType")
            .WithDisplayName("ProgramType")
            .WithTags("ProgramType")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateProgramType).WithName("CreateProgramType");
        groupMap.MapPut("/edit/{id}", EditProgramType).WithName("EditProgramType");
        groupMap.MapDelete("/delete/{id}", DeleteProgramType).WithName("DeleteProgramType");
        groupMap.MapGet("/select", SelectProgramType).WithName("ProgramTypeSelect");
        groupMap.MapGet("/list", ListProgramType).WithName("ProgramTypeList");
    }

    #region Private Methods
    private static async Task<IResult> CreateProgramType(
      IMediator mediator,
      AddProgramTypeViewModel model)
    {
        var createCommand = new CreateProgramTypeCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> SelectProgramType(IMediator mediator)
    {
        var createQuery = new SelectProgramTypeQuery();
        Result<List<SelectListItemModel>> result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();

    }

    private static async Task<IResult> ListProgramType(IMediator mediator)
    {
        var createQuery = new ProgramTypeListQuery();
        var result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> EditProgramType(IMediator mediator,
     EditProgramTypeViewModel model)
    {
        var updateCommand = new UpdateProgramTypeCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteProgramType(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteProgramTypeCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }
    #endregion

}
