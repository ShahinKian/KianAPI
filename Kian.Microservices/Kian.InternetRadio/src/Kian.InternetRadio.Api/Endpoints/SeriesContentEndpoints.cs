using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.SeriesContents.Commands;
using Kian.InternetRadio.Business.SeriesContents.Models;
using Kian.InternetRadio.Business.SeriesContents.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record SeriesContentEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/SeriesContent")
            .WithDisplayName("SeriesContent")
            .WithTags("SeriesContent")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateSeriesContent).WithName("CreateSeriesContent");
        groupMap.MapPut("/edit/{id}", EditSeriesContent).WithName("EditSeriesContent");
        groupMap.MapDelete("/delete/{id}", DeleteSeriesContent).WithName("DeleteSeriesContent");
        groupMap.MapGet("/list", ListSeriesContent).WithName("SeriesContentList");
        groupMap.MapGet("/getById/{id}",FindSeriesContentById ).WithName("FindSeriesContentById");
    }

    private static async Task<IResult> CreateSeriesContent(
      IMediator mediator,
     [FromForm]AddSeriesViewModel model)
    {
        var createCommand = new CreateSeriesCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> ListSeriesContent(ISender sender, 
    HttpContext http,[FromQuery]int pageNumber,[FromQuery]int pageSize=10)
    {
        var createQuery = new ListSeriesContentQuery(pageNumber,pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditSeriesContent(IMediator mediator,Guid id,
    [FromForm] EditSeriesViewModel model)
    {
        model.PublicId=id;
        var updateCommand = new UpdateSeriesCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ویرایش شد") : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteSeriesContent(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteSeriesCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindSeriesContentById(IMediator mediator, Guid id)
    {
        var findQuery = new DetailSeriesContentQuery(id) ;
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
