using System.Security.Claims;
using System.Text;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantSecurity
{
    public static void AddTenantSecurity(IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection("BearerTokens").Get<BearerTokensOptions>()
            ?? throw new InvalidOperationException("BearerTokens configuration is required.");
        if (string.IsNullOrWhiteSpace(settings.Key) || Encoding.UTF8.GetByteCount(settings.Key) < 32 ||
            string.IsNullOrWhiteSpace(settings.Issuer) || string.IsNullOrWhiteSpace(settings.Audience))
            throw new InvalidOperationException("Configure a strong JWT key, issuer and audience.");
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = settings.Issuer,
                ValidateAudience = true, ValidAudience = settings.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key)),
                ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                ValidateLifetime = true, RequireExpirationTime = true,
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (context.Principal?.FindFirst("token_use")?.Value != "access" ||
                        !long.TryParse(context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) || id <= 0)
                        context.Fail("Invalid access token.");
                    return Task.CompletedTask;
                }
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("PlatformAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
        });
    }
}
