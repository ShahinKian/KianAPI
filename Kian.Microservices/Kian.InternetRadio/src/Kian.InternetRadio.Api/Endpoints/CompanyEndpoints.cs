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
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Api.Endpoints;

public record CompanyEndpoints : IEndpointDefinition
{

    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/Company")
            .WithDisplayName("Company")
            .WithTags("Company")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapPost("/create", CreateCompany).WithName("CreateCompany");
        groupMap.MapPut("/edit/{id}", EditCompany).WithName("EditCompany");
        groupMap.MapDelete("/delete/{id}", DeleteCompany).WithName("DeleteCompany");
        groupMap.MapGet("/select", SelectCompany).WithName("CompanySelect");
        groupMap.MapGet("/list", ListCompany).WithName("CompanyList");
        groupMap.MapGet("/getById/{id}",FindCompanyById ).WithName("FindCompanyById");
    }

    private static async Task<IResult> CreateCompany(
      IMediator mediator,
     [FromForm]AddCompanyViewModel model)
    {
        var createCommand = new CreateCompanyCommand(model);
        var result = await mediator.Send(createCommand);
        return result.IsSuccess ? Results.Ok("شرکت با موفقیت ثبت شد") : result.ToErrorResult();
    }

    private static async Task<IResult> SelectCompany(IMediator mediator)
    {
        var createQuery = new SelectCompanyItemQuery();
        Result<List<SelectListItemModel>> result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> ListCompany(ISender sender, 
    HttpContext http,[FromQuery]int pageNumber,[FromQuery]int pageSize=10)
    {
        var createQuery = new CompanyListQuery(pageNumber,pageSize);
        var result = await sender.Send(createQuery);
        http.Response.AddPaginationHeader(result.Value);
        return result.IsSuccess ? Results.Ok(result.Value.Items) : result.ToErrorResult();
    }

    private static async Task<IResult> EditCompany(IMediator mediator,
	Guid id,
    [FromForm] EditCompanyViewModel model)
    {
        model.PublicId=id;
        var updateCommand = new UpdateCompanyCommand(model);
        var result = await mediator.Send(updateCommand);
        return result.IsSuccess ? Results.Ok() : result.ToErrorResult();
    }

    private static async Task<IResult> DeleteCompany(IMediator mediator, Guid id)
    {
        var deleteCommand = new DeleteCompanyCommand(id);
        var result = await mediator.Send(deleteCommand);
        return result.IsSuccess ? Results.Ok("شرکت با موفقیت حذف شد") : result.ToErrorResult();
    }

    private static async Task<IResult> FindCompanyById(IMediator mediator, Guid id)
    {
        var findQuery = new CompanyByIdQuery(id) ;
        var result = await mediator.Send(findQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
}
