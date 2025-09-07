using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Kian.Core.Services.Token;

public interface IDeviceDetectionService
{
    string GetDeviceDetails(HttpContext context);
    string GetCurrentRequestDeviceDetails();

    string GetDeviceDetailsHash(HttpContext context);
    string GetCurrentRequestDeviceDetailsHash();

    string GetUserTokenDeviceDetailsHash(ClaimsIdentity claimsIdentity);
    string GetCurrentUserTokenDeviceDetailsHash();

    bool HasUserTokenValidDeviceDetails(ClaimsIdentity claimsIdentity);
    bool HasCurrentUserTokenValidDeviceDetails(); 
}
