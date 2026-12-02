using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Kian.Core.Services.Token;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.DependencyInjection;

namespace Kian.Authorization.Business.Services;

public class TokenValidatorService(
    IUserService userService,
    ITokenStoreService tokenStoreService,
    IDeviceDetectionService deviceDetectionService
) : ITokenValidatorService
{
    private readonly IDeviceDetectionService _deviceDetectionService=
    deviceDetectionService ?? throw new ArgumentNullException(nameof(deviceDetectionService));

    private readonly ITokenStoreService _tokenStoreService=
    tokenStoreService ?? throw new ArgumentNullException(nameof(tokenStoreService));

    private readonly IUserService _userService=
    userService ?? throw new ArgumentNullException(nameof(userService));


    public async Task ValidateAsync(TokenValidatedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var claimIdentity=context?.Principal?.Identity as ClaimsIdentity;
        if(claimIdentity?.Claims==null || !claimIdentity.Claims.Any())
        {
            context.Fail(failureMessage:"This is not our issued token.It has no claims.");
            return;
        }

        if(!_deviceDetectionService.HasUserTokenValidDeviceDetails(claimIdentity))
        {
            context.Fail(failureMessage:"Detected usage of an old token from a new device!!.Please login again!");
            return;
        }

        var serialNumberClaim=claimIdentity.FindFirst(ClaimTypes.SerialNumber);
        if(serialNumberClaim == null)
        {
            context.Fail(failureMessage:"This is not our issued token.It has no serial.");
            return;
        }

        var userIdString=claimIdentity.FindFirst(ClaimTypes.UserData)?.Value;
        if(!long.TryParse(userIdString,NumberStyles.Number,CultureInfo.InvariantCulture,out var userId) || userId <= 0)
        {
            context.Fail(failureMessage:"This is not our issued token.It has no user-id.");
            return ;
        }

        var user=await _userService.FindUserAsync(userId);
        if(user==null || !string.Equals(user.SerialNumber,serialNumberClaim.Value,StringComparison.Ordinal)||
        !user.IsActive || user.IsDeleted)
        {
            // user has changed his/her password/roles/stat/IsActive
            context.Fail(failureMessage:"This token is expired.Please login again.");
            return;
        }
        var roles = await context.HttpContext.RequestServices.GetRequiredService<IRoleService>().FindUserRolesAsync(userId);
        var currentRoles = roles.Select(x => x.RoleName).ToHashSet(StringComparer.Ordinal);
        var tokenRoles = claimIdentity.FindAll(ClaimTypes.Role).Select(x => x.Value).ToHashSet(StringComparer.Ordinal);
        if (!currentRoles.SetEquals(tokenRoles))
        {
            context.Fail("User roles changed. Please login again.");
            return;
        }
        if(context.SecurityToken is not JsonWebToken accessToken ||
        string.IsNullOrWhiteSpace(accessToken.UnsafeToString())
        ||! await _tokenStoreService.IsValidTokenAsync(accessToken.UnsafeToString(),userId))
        {
            context.Fail(failureMessage:"This is not in our database.");
            return;
        }
        // Validation is read-only. Activity tracking belongs to a separate metering flow.
    }
}
