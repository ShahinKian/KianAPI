using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.LiveStreams.Commands;
using Kian.InternetRadio.Business.LiveStreams.Models;
using Kian.InternetRadio.Business.LiveStreams.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record LiveStreamEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/LiveStream")
           .WithDisplayName("LiveStream")
           .WithTags("LiveStream")
           .MapToApiVersion(1)
           .DisableAntiforgery();

        groupMap.MapPost("/create", CreateLiveStream).WithName("CreateLiveStream");
        groupMap.MapPut("/edit/{id}", EditLiveStream).WithName("EditLiveStream");
        groupMap.MapGet("/list", ListLiveStream).WithName("LiveStreamList");
        groupMap.MapGet("/select", SelectLiveStream).WithName("LiveStreamSelect");
        groupMap.MapDelete("/delete/{id}", DeleteLiveStream).WithName("LiveStreamDelete");
        groupMap.MapGet("/getById/{id}", FindLiveStreamById).WithName("FindLiveStreamById");

    }

    #region Private Methods
    private static async Task<IResult> CreateLiveStream(
        IMediator mediator,
        [FromForm] AddLiveStreamViewModel model)
    {

        var createCommand = new CreateLiveStreamCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess 
        ? Results.Ok("اطلاعات با موفقیت ثبت شد") 
        : result.ToErrorResult();
    }

    private static async Task<IResult> EditLiveStream(
    IMediator mediator,
    Guid id,
    [FromForm] EditLiveStreamViewModel model)
    {
        model.PublicId = id;
        var createCommand = new EditLiveStreamCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess 
        ? Results.Ok("اطلاعات با موفقیت ویرایش شد") 
        : result.ToErrorResult();
    }
    private static async Task<IResult> ListLiveStream(ISender sender, 
    HttpContext http, 
    [FromQuery] int pageNumber, 
    [FromQuery] int pageSize=10)
    {

        var createQuery = new LiveStreamListQuery( pageNumber, pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess 
        ? Results.Ok(result.Value.Items) 
        : result.ToErrorResult();
    }

    private static async Task<IResult> SelectLiveStream(IMediator mediator)
    {
        var createQuery = new LiveStreamSelectQuery();
        var result = await mediator.Send(createQuery);
        return result.IsSuccess 
        ? Results.Ok(result.Value) 
        : result.ToErrorResult();
    }
    private static async Task<IResult> DeleteLiveStream(IMediator mediator, Guid id)
    {
        var createCommand = new DeleteLiveStreamCommand(id);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess 
        ? Results.Ok("اطلاعات با موفقیت حذف شد") 
        : result.ToErrorResult();
    }
    private static async Task<IResult> FindLiveStreamById(IMediator mediator, Guid id)
    {
        var findQuery = new LiveStreamByIdQuery(id);
        var result = await mediator.Send(findQuery);
        return result.IsSuccess 
        ? Results.Ok(result.Value) 
        : result.ToErrorResult();
    }
    #endregion
}
