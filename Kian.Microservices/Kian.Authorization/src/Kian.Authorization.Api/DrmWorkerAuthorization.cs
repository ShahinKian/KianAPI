#nullable enable
using System.Security.Cryptography;
using System.Text;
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
        if(string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret)<32)
            return Results.StatusCode(503);
        var header=http.Request.Headers.Authorization.ToString();
        if(header.Length>1024 || !header.StartsWith("Bearer ",StringComparison.Ordinal) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])),
                SHA256.HashData(Encoding.UTF8.GetBytes(secret)))) return Results.Unauthorized();
        if(actor<=0) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var allowed=await db.Users.AsNoTracking().AnyAsync(u=>u.Id==actor && u.IsActive && !u.IsDeleted &&
            (u.LokoutEndDateUtc==null || u.LokoutEndDateUtc<=now) &&
            u.UserRoles.Any(r=>r.Role.RoleName=="Admin"),ct);
        return allowed?Results.NoContent():Results.NotFound();
    }
}
