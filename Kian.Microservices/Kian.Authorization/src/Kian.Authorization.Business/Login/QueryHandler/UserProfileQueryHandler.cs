using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Models;
using Kian.Authorization.Business.Login.Query;
using Kian.Core;
using Kian.Core.Extentions;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace Kian.Authorization.Business.Login.QueryHandler;

public class UserProfileQueryHandler : IRequestHandler<UserProfileQuery, Result<UserProfileViewModel>>
{
    private readonly IHttpContextAccessor _contextAccessor;

    public UserProfileQueryHandler(IHttpContextAccessor contextAccessor)
    {
        _contextAccessor = contextAccessor;
    }

    public Task<Result<UserProfileViewModel>> Handle(UserProfileQuery request, CancellationToken cancellationToken)
    {
        var cliamIdentity=_contextAccessor.HttpContext?.User;
        var userProfileResult=new UserProfileViewModel
        {
            Username=cliamIdentity.Identity.GetUserName(),
            DisplayName=cliamIdentity.Identity.GetUserDisplayName(),
            UserPhoto=cliamIdentity.FindFirst("UserPhoto")?.Value
        };
        return Task.FromResult(Result.Success(userProfileResult));
    }
}
