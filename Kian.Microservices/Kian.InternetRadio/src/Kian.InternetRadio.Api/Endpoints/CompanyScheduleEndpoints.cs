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
using Kian.InternetRadio.Business.CompanySchedules.Commands;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Business.CompanySchedules.Query;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record CompanyScheduleEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/CompanySchedule")
            .WithDisplayName("CompanySchedule")
            .WithTags("CompanySchedule")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateCompanySchedule).WithName("CreateCompanySchedule");
        groupMap.MapGet("/list", ListCompanySchedule).WithName("CompanyScheduleList");
    }

    private static async Task<IResult> CreateCompanySchedule(
      IMediator mediator,
     [FromForm]AddCompanyScheduleViewModel model)
    {
        var createCommand = new CreateCompanyScheduleCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("برنامه جدید با موفقیت در جدول پخش ثبت شد") : result.ToErrorResult();
    }


    private static async Task<IResult> ListCompanySchedule(ISender sender, 
    HttpContext http,
    [AsParameters] CompanyScheduleSearchViewModel model)
    {
        var createQuery = new ListCompanyScheduleQuery(model);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }
}
