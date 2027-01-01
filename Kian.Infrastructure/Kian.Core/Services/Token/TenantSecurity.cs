using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Kian.Core.Services.Token;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantSecurity
{
    public static void AddTenantSecurity(IServiceCollection services, IConfiguration configuration)
    {
        var authority = JwtAuthority.RequireOrigin(configuration["Authorization:Authority"]);
        var issuer = authority.GetLeftPart(UriPartial.Authority);
        var audience = configuration["Authorization:Audience"];
        if (string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Configure Authorization:Audience.");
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
            options.Authority = issuer;
            options.MetadataAddress = issuer + "/.well-known/oauth-authorization-server";
            options.RequireHttpsMetadata = string.Equals(authority.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
            options.BackchannelHttpHandler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            options.BackchannelTimeout = TimeSpan.FromSeconds(5);
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                IssuerValidator = (value, _, _) => string.Equals(value, issuer, StringComparison.Ordinal)
                    ? value : throw new SecurityTokenInvalidIssuerException("Unexpected token issuer."),
                ValidateAudience = true, ValidAudience = audience,
                ValidateIssuerSigningKey = true,
                TryAllIssuerSigningKeys = false,
                ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
                ValidateLifetime = true, RequireExpirationTime = true,
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = ValidateSessionAsync
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("PlatformAdmin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
        });
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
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
}
