using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.Core.Services.Token;

public interface ITokenFactoryService
{
    Task<JwtTokensData> CreateJwtTokensAsync(UserDto user,RoleDto[] roles);
    string GetRefreshTokenSerial(string refreshTokenValue);
}
