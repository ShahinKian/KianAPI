using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.Companies.Commands;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Business.Companies.Query;
using Kian.InternetRadio.Business.VodCenters.Commands;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Business.VodCenters.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record VodCenterEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/VodCenter")
            .WithDisplayName("VodCenter")
            .WithTags("VodCenter")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateVodCenter).WithName("CreateVodCenter");
        groupMap.MapPut("/edit/{id}", EditVodCenter).WithName("EditVodCenter");
        groupMap.MapDelete("/delete/{id}", DeleteVodCenter).WithName("DeleteVodCenter");
        groupMap.MapGet("/select", SelectVodCenter).WithName("VodCenterSelect");
        groupMap.MapGet("/list", ListVodCenter).WithName("VodCenterList");
        groupMap.MapGet("/getById/{id}", FindVodCenterById).WithName("FindVodCenterById");
    }

    private static async Task<IResult> CreateVodCenter(
      IMediator mediator,
     AddVodCenterViewModel model)
    {
        var createCommand = new CreateVodCenterCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> SelectVodCenter(IMediator mediator)
    {
        var createQuery = new SelectListVodCenterQuery();
        Result<List<SelectListItemModel>> result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> ListVodCenter(ISender sender,
    HttpContext http, [FromQuery] int pageNumber, [FromQuery] int pageSize = 10)
    {
        var createQuery = new ListVodCenterQuery(pageNumber, pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditVodCenter(IMediator mediator, Guid id,
    EditVodCenterViewModel model)
    {
        model.PublicId = id;
        var updateCommand = new UpdateVodCenterCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ویرایش شد") : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteVodCenter(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteVodCenterCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindVodCenterById(IMediator mediator, Guid id)
    {
        var findQuery = new VodCenterGetByIdQuery(id);
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
