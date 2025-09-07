using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.SingleContents.Commands;
using Kian.InternetRadio.Business.SingleContents.Models;
using Kian.InternetRadio.Business.SingleContents.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record SingleContentEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/SingleContent")
            .WithDisplayName("SingleContent")
            .WithTags("SingleContent")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateSingleContent).WithName("CreateSingleContent");
        groupMap.MapPut("/edit/{id}", EditSingleContent).WithName("EditSingleContent");
        groupMap.MapDelete("/delete/{id}", DeleteSingleContent).WithName("DeleteSingleContent");
        groupMap.MapGet("/list", ListSingleContent).WithName("SingleContentList");
        groupMap.MapGet("/getById/{id}",FindSingleContentById ).WithName("FindSingleContentById");
    }

    private static async Task<IResult> CreateSingleContent(
      IMediator mediator,
     [FromForm]AddSingleViewModel model)
    {
        var createCommand = new CreateSingleCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> ListSingleContent(ISender sender, 
    HttpContext http,[FromQuery]int pageNumber,[FromQuery]int pageSize=10)
    {
        var createQuery = new ListSingleContentQuery(pageNumber,pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditSingleContent(IMediator mediator,Guid id,
    [FromForm] EditSingleViewModel model)
    {
        model.PublicId=id;
        var updateCommand = new UpdateSingleCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ویرایش شد") : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteSingleContent(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteSingleCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindSingleContentById(IMediator mediator, Guid id)
    {
        var findQuery = new DetailSingleContentQuery(id) ;
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
