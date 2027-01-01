using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentStructureEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/contents/{parent:guid}/children", Children);
        group.MapPut("/contents/{parent:guid}/children", SaveChildren);
    }

    private static Task<bool> Allowed(TenantPermissionService permissions, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct);

    private static bool ValidRelationship(string parent, string child) => (parent,child) switch
    {
        ("Series","Season" or "Episode") => true,
        ("Season","Episode") => true,
        ("Collection","Single" or "Series" or "Episode") => true,
        _ => false
    };

    private static async Task<IResult> Children(Guid tenant, Guid parent, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 100)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 200) return Results.BadRequest();
        var row = await db.Contents.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == parent,ct);
        if (row is null) return Results.NotFound();
        var children = from relation in db.Relations.AsNoTracking()
            join child in db.Contents.AsNoTracking() on new { relation.TenantId, Id = relation.ChildId }
                equals new { child.TenantId, child.Id }
            where relation.TenantId == tenant && relation.ParentId == parent
            orderby relation.Position
            select new { child.Id, child.Title, child.Structure, child.Status, relation.Position };
        return Results.Ok(new { row.RowVersion, items = await children.Skip((page-1)*size).Take(size).ToListAsync(ct) });
    }

    public sealed record ChildRequest(Guid ContentId, int Position);
    public sealed record ChildrenRequest(byte[] RowVersion, ChildRequest[] Items);

    private static async Task<IResult> SaveChildren(Guid tenant, Guid parent, ChildrenRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (input.RowVersion is null || input.Items is null || input.Items.Length > 500 ||
            input.Items.Any(x => x is null || x.ContentId == parent || x.ContentId == Guid.Empty || x.Position is < 1 or > 100000) ||
            input.Items.Select(x => x.ContentId).Distinct().Count() != input.Items.Length ||
            input.Items.Select(x => x.Position).Distinct().Count() != input.Items.Length) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == parent,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Draft", StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if (row.Structure is not ("Series" or "Season" or "Collection")) return Results.BadRequest();
        var ids = input.Items.Select(x => x.ContentId).ToArray();
        var children = await db.Contents.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.Id)).ToListAsync(ct);
        if (children.Count != ids.Length) return Results.NotFound();
        if (children.Any(x => string.Equals(x.Status, "Archived", StringComparison.Ordinal) || !ValidRelationship(row.Structure,x.Structure))) return Results.BadRequest();
        // Series and season are structural parents; collections are non-owning references.
        if (!string.Equals(row.Structure, "Collection", StringComparison.Ordinal) && await (from relation in db.Relations
            join other in db.Contents on new { relation.TenantId, Id = relation.ParentId } equals new { other.TenantId, other.Id }
            where relation.TenantId == tenant && relation.ParentId != parent && ids.Contains(relation.ChildId) &&
                other.Structure != "Collection" select relation).AnyAsync(ct))
            return Results.Conflict("A structural parent already exists.");
        db.Entry(row).Property(x => x.Title).IsModified = true;
        await db.Relations.Where(x => x.TenantId == tenant && x.ParentId == parent).ExecuteDeleteAsync(ct);
        await db.Relations.AddRangeAsync(input.Items.Select(x => new LibraryRelation
        { TenantId = tenant, ParentId = parent, ChildId = x.ContentId, Position = x.Position }),ct);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.RowVersion });
    }
}
