using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Commands;
using Kian.Authorization.Business.Login.Models;
using Kian.Core.Services.Endpoints;
using MediatR;
using Kian.Core.Exceptions;
using Kian.Core.Domain.Dtos;
using Kian.Authorization.Business.Login.Query;
using Kian.Core;

namespace Kian.Authorization.Api.Endpoints;

public class AuthEndpoints : IEndpointDefinition
{
    public void RegisterEndpoints(RouteGroupBuilder group)
    {
        var groupMap = group.MapGroup("/Auth")
        .WithDisplayName("Auth")
        .WithTags("Auth")
        .MapToApiVersion(1)
        .DisableAntiforgery();

        groupMap.MapPost("/login", Login)
        .WithName("Login")
        .AllowAnonymous();

        groupMap.MapPost("/refreshToken", RefreshToken)
        .WithName("RefreshToken")
        .AllowAnonymous();

        groupMap.MapPost("/logout", Logout)
        .WithName("Logout")
        .RequireAuthorization();
    }

    #region Private Methods
    private static async Task<IResult> Login(ISender sender, LoginViewModel model)
    {
        var createCommand = new LoginCommand(model);
        var result = await sender.Send(createCommand);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }


    private static async Task<IResult> RefreshToken(ISender sender, Token model)
    {
        Console.WriteLine("token is");
        Console.WriteLine(model.RefreshToken);
        var createCommand = new RefreshTokenCommand(model);
        var result = await sender.Send(createCommand);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }

    private static async Task<IResult> Logout(ISender sender, string refreshToken)
    {
        var createCommand = new LogoutCommnand(refreshToken);
        var result = await sender.Send(createCommand);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResult();
    }
    #endregion
}
