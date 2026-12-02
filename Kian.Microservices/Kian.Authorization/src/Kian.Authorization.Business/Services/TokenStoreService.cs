using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;
using Kian.Core.Domain.Dtos;
using Kian.Core.Services.Security;
using Kian.Core.Services.Token;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kian.Authorization.Business.Services;

public class TokenStoreService : EntityRepository<UserToken>, ITokenStoreService
{

    private readonly IOptionsSnapshot<BearerTokensOptions> _configuration;
    private readonly ITokenFactoryService _tokenFactoryService;
    private readonly ISecurityService _securityService;

    public TokenStoreService(IUnitOfWork unitOfWork,
    IOptionsSnapshot<BearerTokensOptions> configuration,
    ITokenFactoryService tokenFactoryService,
    ISecurityService securityService
    )
    : base(unitOfWork)
    {
        _configuration = configuration;
        _tokenFactoryService = tokenFactoryService;
        _securityService = securityService;
    }

    public async Task AddUserTokenAsync(UserToken userToken)
    {
        ArgumentNullException.ThrowIfNull(userToken);
        if (!_configuration.Value.AllowMultipleLoginsFromTheSameUser)
        {
            await InvalidateUserTokensAsync(userToken.UserId);
        }
        await DeleteTokensWithSameRefreshTokenSourceAsync(userToken.RefreshTokenIdHashSource);
        _entity.Add(userToken);
    }

    public async Task AddUserTokenAsync(User user,
    string refreshTokenSerial,
    string accessToken,
    string refreshTokenSourceSerial)
    {
        ArgumentNullException.ThrowIfNull(user);

        var now = DateTimeOffset.UtcNow;

        var token = new UserToken
        {
            UserId = user.Id,
            // Refresh token handles should be treated as secrets and should be stored hashed
            RefreshTokenIdHash = _securityService.GetSha256Hash(refreshTokenSerial),
            RefreshTokenIdHashSource = string.IsNullOrWhiteSpace(refreshTokenSourceSerial)
         ? null : _securityService.GetSha256Hash(refreshTokenSourceSerial),
            AccessTokenHash = _securityService.GetSha256Hash(accessToken),
            RefreshTokenExpiresDateTime = now.AddMinutes(_configuration.Value.RefreshTokenExpirationMinutes),
            AccessTokenExpiresDateTime = now.AddMinutes(_configuration.Value.AccessTokenExpirationMinutes),
            PublicId=Guid.NewGuid()
        };

        await AddUserTokenAsync(token);

    }

    public async Task RevokeAccessTokenAsync(string accessToken, long userId)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(accessToken)) return;
        var hash = _securityService.GetSha256Hash(accessToken);
        var tokens = await _entity.Where(x => x.UserId == userId && x.AccessTokenHash == hash).ToListAsync();
        _entity.RemoveRange(tokens);
    }

    public async Task DeleteExpiredTokensAsync()
    {
        var now = DateTimeOffset.UtcNow;
        await _entity.Where(x => x.RefreshTokenExpiresDateTime < now)
        .ForEachAsync(userToken => _entity.Remove(userToken));
    }

    public async Task DeleteTokenAsync(string refreshTokenValue)
    {
        var token = await FindTokenAsync(refreshTokenValue);
        if (token != null)
        {
            _entity.Remove(token);
        }
    }

    public async Task DeleteTokensWithSameRefreshTokenSourceAsync(string refreshTokenIdHashSource)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenIdHashSource))
        {
            return;
        }
        await _entity.Where(t => t.RefreshTokenIdHashSource == refreshTokenIdHashSource ||
        t.RefreshTokenIdHash == refreshTokenIdHashSource)
        .ForEachAsync(userToken => _entity.Remove(userToken));
    }

    public Task<UserToken> FindTokenAsync(string refreshTokenValue)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenValue))
        {
            return Task.FromResult<UserToken>(result: null);
        }
        var refreshTokenSerial = _tokenFactoryService.GetRefreshTokenSerial(refreshTokenValue);
        if (string.IsNullOrWhiteSpace(refreshTokenSerial))
        {
            return Task.FromResult<UserToken>(result: null);
        }
        var refreshTokenIdHash = _securityService.GetSha256Hash(refreshTokenSerial);
        return _entity.Include(x => x.User).FirstOrDefaultAsync(x => x.RefreshTokenIdHash == refreshTokenIdHash && x.RefreshTokenExpiresDateTime > DateTimeOffset.UtcNow);
    }

    public async Task InvalidateUserTokensAsync(long userId) =>
    await _entity.Where(x => x.UserId == userId)
    .ForEachAsync(userToken => _entity.Remove(userToken));


    public async Task<bool> IsValidTokenAsync(string accessToken, long userId)
    {
        var accessTokenHash = _securityService.GetSha256Hash(accessToken);
        var userToken = await _entity.FirstOrDefaultAsync(x => x.AccessTokenHash == accessTokenHash && x.UserId == userId);
        return userToken?.AccessTokenExpiresDateTime > DateTimeOffset.UtcNow;
    }

    public async Task RevokeUserBearerTokensAsync(string userIdValue, string refreshTokenValue)
    {
        if (!long.TryParse(userIdValue, NumberStyles.None, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
            return;
        if (_configuration.Value.AllowSignoutAllUserActiveClients)
        {
            await InvalidateUserTokensAsync(userId);
            return;
        }
        var serial = _tokenFactoryService.GetRefreshTokenSerial(refreshTokenValue);
        if (string.IsNullOrWhiteSpace(serial)) return;
        var hash = _securityService.GetSha256Hash(serial);
        var tokens = await _entity.Where(t => t.UserId == userId &&
            (t.RefreshTokenIdHash == hash || t.RefreshTokenIdHashSource == hash)).ToListAsync();
        _entity.RemoveRange(tokens);
    }
}
