using Kian.Authorization.Business.Services;
using Kian.Core.Domain.Dtos;
using Microsoft.Extensions.Options;

namespace Kian.Authorization.Api;

public static class JwtDiscoveryEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/.well-known/oauth-authorization-server", Metadata).AllowAnonymous();
        app.MapGet("/.well-known/jwks.json", Keys).AllowAnonymous();
    }

    private static IResult Metadata(IOptions<BearerTokensOptions> options)
    {
        var issuer = options.Value.Issuer;
        return Results.Json(new { issuer, jwks_uri = issuer + "/.well-known/jwks.json" });
    }

    private static IResult Keys(JwtSigningKeys keys, HttpContext http)
    {
        http.Response.Headers.CacheControl = "public, max-age=60";
        return Results.Json(new { keys = keys.PublicKeys });
    }
}
