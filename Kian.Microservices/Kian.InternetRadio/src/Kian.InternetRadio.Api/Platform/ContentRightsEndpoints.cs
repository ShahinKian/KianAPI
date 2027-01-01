using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentRightsEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        RegionalRightsEndpoints.Map(group);
        ContentAccessEndpoints.Map(group);
        group.MapGet("/contents/{content:guid}/rights", Read);
        group.MapPut("/contents/{content:guid}/rights", Save);
    }

    private static Task<bool> Allowed(TenantPermissionService permissions, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentRightsManage,null,ct);

    public sealed record RightsRequest(string RightsHolder, string LicenseReference, DateTimeOffset ValidFromUtc,
        DateTimeOffset? ValidUntilUtc, bool AllowOnDemand, bool AllowLinear, bool AllowAdvertising, byte[] RowVersion);

    private static async Task<IResult> Read(Guid tenant, Guid content, LibraryDbContext db, TenantPermissionService permissions,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        var row = await db.Rights.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.ContentId == content,ct);
        return row is null ? Results.NotFound() : Results.Ok(row);
    }

    private static async Task<IResult> Save(Guid tenant, Guid content, RightsRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.RightsHolder) || input.RightsHolder.Length > 200 ||
            string.IsNullOrWhiteSpace(input.LicenseReference) || input.LicenseReference.Length > 300 ||
            input.ValidUntilUtc <= input.ValidFromUtc || input.RowVersion is null) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var item = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content,ct);
        if (item is null) return Results.NotFound();
        if (!string.Equals(item.Status, "Draft", StringComparison.Ordinal) || !item.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var row = await db.Rights.SingleOrDefaultAsync(x => x.TenantId == tenant && x.ContentId == content,ct);
        if (row is null)
        {
            row = new ContentRights { TenantId = tenant, ContentId = content };
            db.Rights.Add(row);
        }
        row.RightsHolder = input.RightsHolder.Trim();
        row.LicenseReference = input.LicenseReference.Trim();
        row.ValidFromUtc = input.ValidFromUtc.ToUniversalTime();
        row.ValidUntilUtc = input.ValidUntilUtc?.ToUniversalTime();
        row.AllowOnDemand = input.AllowOnDemand;
        row.AllowLinear = input.AllowLinear;
        row.AllowAdvertising = input.AllowAdvertising;
        db.Entry(item).Property(x => x.Title).IsModified = true;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { item.RowVersion });
    }
}
