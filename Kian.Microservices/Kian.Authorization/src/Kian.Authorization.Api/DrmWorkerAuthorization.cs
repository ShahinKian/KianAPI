#nullable enable
using Kian.Authorization.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace Kian.Authorization.Api;

// Dedicated service credential, never a stored user JWT.
public static class DrmWorkerAuthorization
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/internal/drm/actors/{actor:long}/admin",Check).AllowAnonymous();
    }

    private static async Task<IResult> Check(long actor,HttpContext http,IConfiguration config,AuthDbContext db,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="no-store";
        var secret=config["InternalServices:DrmVerification:Token"];
        if(!DrmServiceCredential.Configured(secret)) return Results.StatusCode(503);
        if(!DrmServiceCredential.Matches(secret,http.Request.Headers.Authorization.ToString())) return Results.Unauthorized();
        if(actor<=0) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var allowed=await db.Users.AsNoTracking().AnyAsync(u=>u.Id==actor && u.IsActive && !u.IsDeleted &&
            (u.LokoutEndDateUtc==null || u.LokoutEndDateUtc<=now) &&
            u.UserRoles.Any(r=>r.Role.RoleName=="Admin"),ct);
        return allowed?Results.NoContent():Results.NotFound();
    }
}
