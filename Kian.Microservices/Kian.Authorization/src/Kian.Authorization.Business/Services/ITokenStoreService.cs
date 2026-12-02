using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;

namespace Kian.Authorization.Business.Services;

public interface ITokenStoreService:IEntityRepository<UserToken>
{
    Task AddUserTokenAsync(UserToken userToken);
    Task AddUserTokenAsync(User user, string refreshTokenSerial, string accessToken, string refreshTokenSourceSerial);
    Task<bool> IsValidTokenAsync(string accessToken, long userId);
    Task RevokeAccessTokenAsync(string accessToken, long userId);
    Task DeleteExpiredTokensAsync();
    Task<UserToken> FindTokenAsync(string refreshTokenValue);
    Task DeleteTokenAsync(string refreshTokenValue);
    Task DeleteTokensWithSameRefreshTokenSourceAsync(string refreshTokenIdHashSource);
    Task InvalidateUserTokensAsync(long userId);
    Task RevokeUserBearerTokensAsync(string userIdValue, string refreshTokenValue);
}
