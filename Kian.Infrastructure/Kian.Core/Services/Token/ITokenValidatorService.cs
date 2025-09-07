using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Kian.Core.Services.Token;

public interface ITokenValidatorService
{
    Task ValidateAsync(TokenValidatedContext context);
}
