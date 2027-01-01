using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentMetadataEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/categories", Categories);
        group.MapPost("/categories", CreateCategory);
        group.MapGet("/people", People);
        group.MapPost("/people", CreatePerson);
        group.MapPut("/contents/{content:guid}/metadata", SaveMetadata);
        group.MapGet("/contents/{content:guid}/metadata", ReadMetadata);
    }

    private static Task<bool> Allowed(TenantPermissionService permissions, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        permissions.AllowsAsync(user, tenant, TenantPermissions.ContentMetadata, null, ct);

    private static bool ValidText(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;
    private static string Normalize(string value) => value.Normalize(NormalizationForm.FormKC).Replace('ي', 'ی').Replace('ك', 'ک').Trim();

    public sealed record CategoryRequest(string Name, string Slug, Guid? ParentId);
    private static async Task<IResult> CreateCategory(Guid tenant, CategoryRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (!ValidText(input.Name,200) || !ValidText(input.Slug,100) ||
            input.Slug.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return Results.BadRequest();
        var slug = input.Slug.ToLowerInvariant();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if (await db.Categories.AnyAsync(x => x.TenantId == tenant && x.Slug == slug,ct)) return Results.Conflict();
        var parent = input.ParentId;
        var depth = 0;
        while (parent.HasValue)
        {
            if (++depth > 8) return Results.BadRequest("Category depth exceeds eight.");
            var row = await db.Categories.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == parent.Value,ct);
            if (row is null) return Results.NotFound();
            parent = row.ParentId;
        }
        var category = new ContentCategory { TenantId = tenant, ParentId = input.ParentId, Name = Normalize(input.Name), Slug = slug };
        db.Categories.Add(category); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { category.Id });
    }

    private static async Task<IResult> Categories(Guid tenant, LibraryDbContext db, TenantPermissionService permissions,
        ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 100)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 200) return Results.BadRequest();
        return Results.Ok(await db.Categories.AsNoTracking().Where(x => x.TenantId == tenant)
            .OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    public sealed record PersonRequest(string Name, string Biography);
    private static async Task<IResult> CreatePerson(Guid tenant, PersonRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (!ValidText(input.Name,200) || input.Biography is null || input.Biography.Length > 2000) return Results.BadRequest();
        var person = new ContentPerson { TenantId = tenant, Name = Normalize(input.Name), Biography = input.Biography };
        db.People.Add(person); await db.SaveChangesAsync(ct); return Results.Ok(new { person.Id });
    }

    private static async Task<IResult> People(Guid tenant, LibraryDbContext db, TenantPermissionService permissions,
        ClaimsPrincipal user, CancellationToken ct, string? q = null, int page = 1, int size = 25)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100 || q?.Length > 200) return Results.BadRequest();
        var query = db.People.AsNoTracking().Where(x => x.TenantId == tenant);
        if (!string.IsNullOrWhiteSpace(q)) { var name = Normalize(q); query = query.Where(x => x.Name.Contains(name)); }
        return Results.Ok(await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    public sealed record CreditRequest(Guid PersonId, string Role);
    public sealed record MetadataRequest(Guid[] CategoryIds, CreditRequest[] Credits, string[] Keywords, byte[] RowVersion);
    private static async Task<IResult> SaveMetadata(Guid tenant, Guid content, MetadataRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (input.CategoryIds is null || input.Credits is null || input.Keywords is null || input.RowVersion is null ||
            input.CategoryIds.Length > 50 || input.Credits.Length > 100 || input.Keywords.Length > 100 ||
            input.Credits.Any(x => x is null || !ValidText(x.Role,80)) ||
            input.Keywords.Any(x => !ValidText(x,100))) return Results.BadRequest();
        var categories = input.CategoryIds.Distinct().ToArray();
        var people = input.Credits.Select(x => x.PersonId).Distinct().ToArray();
        var credits = input.Credits.Select(x => new CreditRequest(x.PersonId,Normalize(x.Role))).Distinct().ToArray();
        var keywords = input.Keywords.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (keywords.Any(x => !ValidText(x,100)) || credits.Any(x => !ValidText(x.Role,80))) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Draft", StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if (await db.Categories.CountAsync(x => x.TenantId == tenant && categories.Contains(x.Id),ct) != categories.Length ||
            await db.People.CountAsync(x => x.TenantId == tenant && people.Contains(x.Id),ct) != people.Length) return Results.NotFound();
        db.Entry(row).Property(x => x.Title).IsModified = true;
        await db.CategoryLinks.Where(x => x.TenantId == tenant && x.ContentId == content).ExecuteDeleteAsync(ct);
        await db.Credits.Where(x => x.TenantId == tenant && x.ContentId == content).ExecuteDeleteAsync(ct);
        await db.Keywords.Where(x => x.TenantId == tenant && x.ContentId == content).ExecuteDeleteAsync(ct);
        await db.CategoryLinks.AddRangeAsync(categories.Select(x => new ContentCategoryLink { TenantId = tenant, ContentId = content, CategoryId = x }),ct);
        await db.Credits.AddRangeAsync(credits.Select(x => new ContentCredit { TenantId = tenant, ContentId = content, PersonId = x.PersonId, Role = x.Role }),ct);
        await db.Keywords.AddRangeAsync(keywords.Select(x => new ContentKeyword { TenantId = tenant, ContentId = content, Value = x }),ct);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.RowVersion });
    }

    private static async Task<IResult> ReadMetadata(Guid tenant, Guid content, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        var row = await db.Contents.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content,ct);
        if (row is null) return Results.NotFound();
        return Results.Ok(new { row.RowVersion,
            categories = await db.CategoryLinks.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content).Select(x => x.CategoryId).ToListAsync(ct),
            credits = await db.Credits.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content).Select(x => new { x.PersonId,x.Role }).ToListAsync(ct),
            keywords = await db.Keywords.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content).Select(x => x.Value).ToListAsync(ct) });
    }
}
