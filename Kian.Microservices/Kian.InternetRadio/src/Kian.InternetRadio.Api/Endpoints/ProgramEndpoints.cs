using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.Programs.Commands;
using Kian.InternetRadio.Business.Programs.Models;
using Kian.InternetRadio.Business.Programs.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public class ProgramEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {

        var groupMap = group.MapGroup("/Program")
           .WithDisplayName("Program")
           .WithTags("Program")
           .MapToApiVersion(1)
           .DisableAntiforgery();

        groupMap.MapPost("/create", CreateProgram).WithName("CreateProgram");
        groupMap.MapPut("/edit/{id}", EditProgram).WithName("EditProgram");
        groupMap.MapGet("/list/{radioId}", ListProgram).WithName("ProgramWithRadioIdList");
        groupMap.MapGet("/list", ListProgram).WithName("ProgramList");
        groupMap.MapGet("/select/{radioId}", SelectProgram).WithName("ProgramSelect");
        groupMap.MapDelete("/delete/{id}", DeleteProgram).WithName("ProgramDelete");
        groupMap.MapGet("/getById/{id}", FindProgramById).WithName("FindProgramById");

    }

    #region Private Methods
    private static async Task<IResult> CreateProgram(
        IMediator mediator,
        [FromForm] AddProgramViewModel model)
    {
        var createCommand = new CreateProgramCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> EditProgram(IMediator mediator,Guid id,
    [FromForm] EditProgramViewModel model)
    {
        model.PublicId = id;
        var createCommand = new UpdateProgramCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ویرایش شد.") : result.ToErrorResult();
    }
    
    private static async Task<IResult> ListProgram(IMediator mediator,   
    HttpContext http,
    Guid? radioId, 
    [FromQuery] int pageNumber, 
    [FromQuery] int pageSize=10)
    {
        var createQuery = new ProgramListQuery(radioId,pageNumber,pageSize);
        var result = await mediator.Send(createQuery);
         http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> SelectProgram(IMediator mediator, Guid? radioId)
    {
        var createQuery = new SelectProgramQuery(radioId);
        var result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteProgram(IMediator mediator, Guid id)
    {
        var createCommand = new DeleteProgramCommand(id);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }
    private static async Task<IResult> FindProgramById(IMediator mediator, Guid id)
    {
        var findQuery = new ProgramByIdQuery(id);
        var result = await mediator.Send(findQuery);
        return result.IsSuccess 
        ? Results.Ok(result.Value) 
        : result.ToErrorResult();
    }
    #endregion
}
