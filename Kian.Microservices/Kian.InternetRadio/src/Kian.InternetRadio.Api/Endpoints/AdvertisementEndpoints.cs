using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Services.Endpoints;
using Kian.Core.Exceptions;
using Kian.InternetRadio.Business.Advertisements.Commands;
using Kian.InternetRadio.Business.Advertisements.Models;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Kian.InternetRadio.Business.Advertisements.Query;
using Kian.Core.Extentions;

namespace Kian.InternetRadio.Api.Endpoints;

public class AdvertisementEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/Advertisement")
           .WithDisplayName("Advertisement")
           .WithTags("Advertisement")
           .MapToApiVersion(1)
           .DisableAntiforgery();

        groupMap.MapPost("/create", CreateAdvertisement).WithName("CreateAdvertisement");
        groupMap.MapGet("/list", ListAdvertisement).WithName("ListAdvertisement");

    }

    #region Private Methods
    private static async Task<IResult> CreateAdvertisement(
        IMediator mediator,
        AddAdvertisementViewModel model)
    {

        var createCommand = new CreateAdvertisementCommand(model);
        var result = await mediator.Send(createCommand);

        return result.IsSuccess
        ? Results.Ok("اطلاعات با موفقیت ثبت شد")
        : result.ToErrorResult();
    }

    private static async Task<IResult> ListAdvertisement(ISender sender,  
    HttpContext http, 
    [FromQuery] int pageNumber, 
    [FromQuery] int pageSize=10)
    {

        var createQuery = new ListAdvertisementQuery(pageNumber, pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess 
        ? Results.Ok(result.Value.Items) 
        : result.ToErrorResult();
    }

    #endregion
}
