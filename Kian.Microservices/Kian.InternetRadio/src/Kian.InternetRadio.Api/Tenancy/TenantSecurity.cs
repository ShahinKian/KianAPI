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
        var endpoint = configuration["Authorization:InternalBaseUrl"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && !(string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !string.Equals(uri.AbsolutePath, "/", StringComparison.Ordinal))
            throw new InvalidOperationException("Configure Authorization:InternalBaseUrl as HTTPS or loopback HTTP.");
        services.AddHttpClient<CentralSessionValidator>(client =>
        {
            client.BaseAddress = uri;
            client.Timeout = TimeSpan.FromSeconds(3);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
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
                OnTokenValidated = async context =>
                {
                    if (!string.Equals(context.Principal?.FindFirst("token_use")?.Value, "access", StringComparison.Ordinal) ||
                        !long.TryParse(context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var id) || id <= 0)
                    {
                        context.Fail("Invalid access token.");
                        return;
                    }
                    var token = (context.SecurityToken as Microsoft.IdentityModel.JsonWebTokens.JsonWebToken)?.EncodedToken;
                    if (string.IsNullOrEmpty(token) ||
                        !await context.HttpContext.RequestServices.GetRequiredService<CentralSessionValidator>()
                            .IsValidAsync(token, context.Request.Headers.UserAgent.ToString(), context.HttpContext.RequestAborted))
                        context.Fail("Session invalid or authorization unavailable.");
                }
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("PlatformAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
        });
    }
}
