using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Query;
using Kian.Authorization.Business.Services;
using Kian.Authorization.Domain.Entities;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.Core.Services.Token;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Kian.Authorization.Business.Login.QueryHandler;

public class LogoutCommnandHandler : IRequestHandler<LogoutCommnand, Result<bool>>
{
    private readonly ITokenStoreService _tokenStoreService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAntiForgeryCookieService _antiForgeryCookie;
    private readonly IUnitOfWork _unitOfWork;

    public LogoutCommnandHandler(ITokenStoreService tokenStoreService,
    IHttpContextAccessor httpContextAccessor,
    IAntiForgeryCookieService antiForgeryCookie,
    IUnitOfWork unitOfWork)
    {
        _tokenStoreService = tokenStoreService;
        _httpContextAccessor = httpContextAccessor;
        _antiForgeryCookie = antiForgeryCookie;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<bool>> Handle(LogoutCommnand request, CancellationToken cancellationToken)
    {
        var claimIdentity=_httpContextAccessor.HttpContext?.User.Identity as ClaimsIdentity;
        var userIdValue=claimIdentity?.FindFirst(ClaimTypes.UserData)?.Value;
        
        // The Jwt implementation does not support "revoke OAuth token" (logout) by design.
        // Delete the user's tokens from the database (revoke its bearer token)
        if (long.TryParse(userIdValue, out var userId) && userId > 0)
        {
            var header = _httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();
            if (header != null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                await _tokenStoreService.RevokeAccessTokenAsync(header[7..].Trim(), userId);
        }
        await _tokenStoreService.RevokeUserBearerTokensAsync(userIdValue,request.refreshToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _antiForgeryCookie.DeleteAntiForgeryCookies();
        return Result.Success(true);

    }
}
