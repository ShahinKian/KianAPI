using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.MediaFiles.Commands;
using Kian.InternetRadio.Business.MediaFiles.Models;
using Kian.InternetRadio.Business.MediaFiles.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record MediaFileEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/MediaFile")
            .WithDisplayName("MediaFile")
            .WithTags("MediaFile")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateMediaFile).WithName("CreateMediaFile");
        groupMap.MapPut("/edit/{id}", EditMediaFile).WithName("EditMediaFile");
        groupMap.MapDelete("/delete/{id}", DeleteMediaFile).WithName("DeleteMediaFile");
        groupMap.MapGet("/list", ListMediaFile).WithName("MediaFileList");
        groupMap.MapGet("/getById/{id}",FindMediaFileById ).WithName("FindMediaFileById");
    }

    private static async Task<IResult> CreateMediaFile(
      IMediator mediator,
     [FromForm]AddMediaFileViewModel model)
    {
        var createCommand = new CreateMediaFileCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> ListMediaFile(ISender sender, 
    HttpContext http,[FromQuery]int pageNumber,[FromQuery]int pageSize=10)
    {
        var createQuery = new ListMediaFileQuery(pageNumber,pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditMediaFile(IMediator mediator,Guid id,
    [FromForm] EditMediaFileViewModel model)
    {
        model.PublicId=id;
        var updateCommand = new UpdateMediaFileCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteMediaFile(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteMediaFileCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("شرکت با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindMediaFileById(IMediator mediator, Guid id)
    {
        var findQuery = new DetailMediaFileQuery(id) ;
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
