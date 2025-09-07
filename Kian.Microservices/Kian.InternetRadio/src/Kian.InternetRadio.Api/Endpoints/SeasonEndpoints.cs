using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.Seasons.Commands;
using Kian.InternetRadio.Business.Seasons.Models;
using Kian.InternetRadio.Business.Seasons.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record SeasonEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/Season")
            .WithDisplayName("Season")
            .WithTags("Season")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateSeason).WithName("CreateSeason");
        groupMap.MapPut("/edit/{id}", EditSeason).WithName("EditSeason");
        groupMap.MapDelete("/delete/{id}", DeleteSeason).WithName("DeleteSeason");
        groupMap.MapGet("/list", ListSeason).WithName("SeasonList");
        groupMap.MapGet("/getById/{id}",FindSeasonById ).WithName("FindSeasonById");
    }

    private static async Task<IResult> CreateSeason(
      IMediator mediator,
     [FromForm]AddSeasonViewModel model)
    {
        var createCommand = new CreateSeasonCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("اطلاعات با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> ListSeason(ISender sender, 
    HttpContext http,[FromQuery]int pageNumber,[FromQuery]int pageSize=10)
    {
        var createQuery = new ListSeasonQuery(pageNumber,pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditSeason(IMediator mediator,Guid id,
    [FromForm] EditSeasonViewModel model)
    {
        model.PublicId=id;
        var updateCommand = new UpdateSeasonCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteSeason(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteSeasonCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("شرکت با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindSeasonById(IMediator mediator, Guid id)
    {
        var findQuery = new DetailSeasonQuery(id) ;
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
