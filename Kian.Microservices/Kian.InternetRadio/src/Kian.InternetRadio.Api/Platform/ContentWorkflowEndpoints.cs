using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentWorkflowEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/contents", List);
        group.MapPut("/contents/{content:guid}", Edit);
        group.MapPost("/contents/{content:guid}/transition", Transition);
        group.MapGet("/contents/{content:guid}/revisions", History);
    }

    private static long Actor(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0;

    private static Task<bool> Allowed(TenantPermissionService permissions, ClaimsPrincipal user, Guid tenant,
        string permission, CancellationToken ct) => permissions.AllowsAsync(user, tenant, permission, null, ct);

    private static async Task<IResult> List(Guid tenant, LibraryDbContext db, TenantPermissionService permissions,
        ClaimsPrincipal user, CancellationToken ct, string? status = null, int page = 1, int size = 25)
    {
        if (!await Allowed(permissions,user,tenant,TenantPermissions.ContentEdit,ct) &&
            !await Allowed(permissions,user,tenant,TenantPermissions.ContentReview,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100 ||
            status is not (null or "Draft" or "InReview" or "Approved" or "Published" or "Archived")) return Results.BadRequest();
        var query = db.Contents.AsNoTracking().Where(x => x.TenantId == tenant);
        if (status is not null) query = query.Where(x => x.Status == status);
        return Results.Ok(await query.OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id)
            .Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    public sealed record EditRequest(string Title, string Description, byte[] RowVersion);
    private static async Task<IResult> Edit(Guid tenant, Guid content, EditRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,TenantPermissions.ContentEdit,ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 300 || input.Description is null ||
            input.Description.Length > 4000 || input.RowVersion is null) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Draft", StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        await ContentWorkflowService.RecordAsync(db,row,Actor(user),"BeforeEdit","",ct);
        row.Title = input.Title.Trim(); row.Description = input.Description;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.RowVersion });
    }

    public sealed record TransitionRequest(string Target, string Note, byte[] RowVersion);
    private static async Task<IResult> Transition(Guid tenant, Guid content, TransitionRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (input.Target is not ("Draft" or "InReview" or "Approved" or "Archived") ||
            input.Note is null || input.Note.Length > 1000 || input.RowVersion is null) return Results.BadRequest();
        var edit = await Allowed(permissions,user,tenant,TenantPermissions.ContentEdit,ct);
        var review = await Allowed(permissions,user,tenant,TenantPermissions.ContentReview,ct);
        if (!edit && !review) return Results.NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content,ct);
        if (row is null) return Results.NotFound();
        if (row.ClassroomPrivate && input.Target is not ("Draft" or "Archived"))return Results.Conflict("Private classroom content cannot enter general publication.");
        if (!row.RowVersion.SequenceEqual(input.RowVersion) ||
            !ContentWorkflowService.CanTransition(row.Status,input.Target)) return Results.Conflict();
        var requiresReview = row.Status is "InReview" or "Approved" or "Published" || string.Equals(input.Target, "Archived", StringComparison.Ordinal);
        if (requiresReview ? !review : !edit) return Results.NotFound();
        if (string.Equals(input.Target, "Archived", StringComparison.Ordinal))
            await db.Publications.Where(x => x.TenantId == tenant && x.ContentId == content)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Enabled,false),ct);
        row.Status = input.Target;
        await ContentWorkflowService.RecordAsync(db,row,Actor(user),"Transition",input.Note,ct);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.Status,row.RowVersion });
    }

    private static async Task<IResult> History(Guid tenant, Guid content, LibraryDbContext db, TenantPermissionService permissions,
        ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 25)
    {
        if (!await Allowed(permissions,user,tenant,TenantPermissions.ContentReview,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        return Results.Ok(await db.Revisions.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content)
            .OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
}
