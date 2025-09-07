using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Commands;
using Kian.Core;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace Kian.Authorization.Business.Login.CommandHandlers;

public class AuthenticateCommandHandler : 
IRequestHandler<AuthenticateCommand, Result<bool>>
{
    private readonly IHttpContextAccessor _contextAccessor;

    public AuthenticateCommandHandler(IHttpContextAccessor contextAccessor)
    {
        _contextAccessor = contextAccessor;
    }

    public Task<Result<bool>> Handle(AuthenticateCommand request, CancellationToken cancellationToken)
    {
        var result=_contextAccessor.HttpContext?.User.Identity.IsAuthenticated ?? false;
        return Task.FromResult(Result.Success(result));
    }
}
