using System;
using System.Collections.Generic;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.Core.Services.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Kian.Core.Services.Token;

public class TokenFactoryService(
    ISecurityService securityService,
    IOptionsSnapshot<BearerTokensOptions> configuration,
    ILogger<TokenFactoryService> logger,
    IDeviceDetectionService deviceDetectionService

) : ITokenFactoryService
{

    #region Fields
    private readonly IOptionsSnapshot<BearerTokensOptions> _configuration =
configuration ?? throw new ArgumentNullException(nameof(configuration));

    private readonly IDeviceDetectionService _deviceDetectionService =
    deviceDetectionService ?? throw new ArgumentNullException(nameof(deviceDetectionService));

    private readonly ILogger<TokenFactoryService> _logger =
    logger ?? throw new ArgumentNullException(nameof(logger));

    private readonly ISecurityService _securityService =
    securityService ?? throw new ArgumentNullException(nameof(securityService));
    #endregion

    #region Create Jwt Token
    public async Task<JwtTokensData> CreateJwtTokensAsync(
        UserDto user,
        RoleDto[] roles)
    {
        if (user is null)
        {
            throw new ArgumentNullException(nameof(user));
        }

        var (accessToken, claims) = await CreateAccessTokenAsync(user, roles);
        var (refreshTokenValue, refreshTokenSerial) = CreateRefreshToken();
        return new JwtTokensData
        {
            AccessToken = accessToken,
            RefreshToken = refreshTokenValue,
            RefreshTokenSerial = refreshTokenSerial,
            Claims = claims
        };

    }
    #endregion

    #region Create Refresh Token
    public string GetRefreshTokenSerial(string refreshTokenValue)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenValue))
        {
            return null;
        }
        ClaimsPrincipal decodedRefreshTokenPrincipal = null;
        try
        {
            decodedRefreshTokenPrincipal = new JwtSecurityTokenHandler().ValidateToken(
             refreshTokenValue,
             new TokenValidationParameters
             {
                 ValidIssuer = _configuration.Value.Issuer,// site that makes the token
                 ValidAudience = _configuration.Value.Audience,// site that consumes the token
                 RequireExpirationTime = true,
                 ValidateIssuer = true,
                 ValidateAudience = true,
                 IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration.Value.Key)),
                 ValidateIssuerSigningKey = true,
                 ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                 ValidateLifetime = true,
                 ClockSkew = TimeSpan.Zero
             },
             out _
            );
        }
        catch (Exception ex)
        {

            // Token validation exceptions can carry sensitive JWT details. Log only the type.
#pragma warning disable S6667 // Deliberate redaction; do not pass the original exception to the logger.
            _logger.LogWarning("Refresh token validation failed: {ExceptionType}", ex.GetType().Name);
#pragma warning restore S6667
        }
        if (decodedRefreshTokenPrincipal?.FindFirst("token_use")?.Value != "refresh") return null;
        return decodedRefreshTokenPrincipal?.Claims
                                   ?.FirstOrDefault(c => string.Equals(
                                    c.Type, ClaimTypes.SerialNumber,
                                    StringComparison.Ordinal))?.Value;
    }
    #endregion

    #region Private method
    private async Task<(string AccessToken, IEnumerable<Claim> Claims)> CreateAccessTokenAsync(UserDto userDto, RoleDto[] roleDtos)
    {
        ArgumentNullException.ThrowIfNull(userDto);
        var claims = new List<Claim>
      {
        //Unique Id all JWT tokens
        new (JwtRegisteredClaimNames.Jti,_securityService.CreateCryptographicallySecureGuid().ToString(),
        ClaimValueTypes.String,_configuration.Value.Issuer),

        //Isuuer
        new (JwtRegisteredClaimNames.Iss,_configuration.Value.Issuer,ClaimValueTypes.String,
        _configuration.Value.Issuer),

        //Issued at
        new (JwtRegisteredClaimNames.Iat,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
        ClaimValueTypes.Integer64,_configuration.Value.Issuer),

        new (ClaimTypes.NameIdentifier,userDto.Id.ToString(),ClaimValueTypes.String,
        _configuration.Value.Issuer),

        new (ClaimTypes.Name,userDto.UserName,ClaimValueTypes.String,_configuration.Value.Issuer),
        new (type:"DisplayName",userDto.DisplayName??"",ClaimValueTypes.String,_configuration.Value.Issuer),
        new (type:"UserPhoto",userDto.UserPhoto??"",ClaimValueTypes.String,_configuration.Value.Issuer),
        new ("token_use", "access"),
        //to invalidate the cookie
        new (ClaimTypes.SerialNumber,userDto.SerialNumber??"",ClaimValueTypes.String,_configuration.Value.Issuer),

        //custom data
        new (ClaimTypes.UserData,userDto.Id.ToString(),ClaimValueTypes.String,_configuration.Value.Issuer),
        new (ClaimTypes.System,_deviceDetectionService.GetCurrentRequestDeviceDetailsHash(),ClaimValueTypes.String,
        _configuration.Value.Issuer)

      };

        //add roles
        foreach (var role in roleDtos)
        {
            claims.Add(new Claim(ClaimTypes.Role, role.RoleName, ClaimValueTypes.String, _configuration.Value.Issuer));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration.Value.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(_configuration.Value.Issuer,
        _configuration.Value.Audience,
        claims, now, now.AddMinutes(_configuration.Value.AccessTokenExpirationMinutes), creds);

        return await Task.FromResult((new JwtSecurityTokenHandler().WriteToken(token), claims));

    }

    private (string RefreshTokenValue, string RefreshTokenSerial) CreateRefreshToken()
    {
        var refreshTokenSerial = _securityService.CreateCryptographicallySecureGuid()
        .ToString()
        .Replace(oldValue: "-", newValue: "", StringComparison.Ordinal);

        var claims = new List<Claim>
        {
            //Unique Id for all Jwt tokens
            new (JwtRegisteredClaimNames.Jti,_securityService.CreateCryptographicallySecureGuid().ToString(),
            ClaimValueTypes.String,_configuration.Value.Issuer),
            
            //Issuer
            new (JwtRegisteredClaimNames.Iss,_configuration.Value.Issuer,
            ClaimValueTypes.String,_configuration.Value.Issuer),

            new (JwtRegisteredClaimNames.Iat,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ClaimValueTypes.Integer64,_configuration.Value.Issuer),

            new ("token_use", "refresh"),
            new (ClaimTypes.SerialNumber,refreshTokenSerial,ClaimValueTypes.String,_configuration.Value.Issuer),
            new (ClaimTypes.System,_deviceDetectionService.GetCurrentRequestDeviceDetailsHash(),ClaimValueTypes.String,_configuration.Value.Issuer),

        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration.Value.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            _configuration.Value.Issuer,
            _configuration.Value.Audience,
            claims,
            now,
            now.AddMinutes(_configuration.Value.RefreshTokenExpirationMinutes),
            creds);
        var refreshTokenValue = new JwtSecurityTokenHandler().WriteToken(token);
        return (refreshTokenValue, refreshTokenSerial);

    }
    #endregion

}
