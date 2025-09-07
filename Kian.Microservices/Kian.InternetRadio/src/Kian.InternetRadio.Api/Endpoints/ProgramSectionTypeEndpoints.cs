using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Exceptions;
using Kian.Core.Services.Endpoints;
using Kian.InternetRadio.Business.ProgramSectionTypes.Query;
using MediatR;

namespace Kian.InternetRadio.Api.Endpoints;

public class ProgramSectionTypeEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/ProgramSectionType")
            .WithDisplayName("ProgramSectionType")
            .WithTags("ProgramSectionType")
            .MapToApiVersion(1)
            .DisableAntiforgery();

        groupMap.MapGet("/select", SelectProgramSectionType).WithName("ProgramSectionTypeSelect");

    }

    #region Private Methods

    private static async Task<IResult> SelectProgramSectionType(IMediator mediator)
    {
        var createQuery = new ProgramSectionTypeQuery();
        var result = await mediator.Send(createQuery);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();

    }


    #endregion
}
