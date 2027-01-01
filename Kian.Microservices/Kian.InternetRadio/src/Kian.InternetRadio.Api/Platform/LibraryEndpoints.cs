using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class LibraryEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/library").RequireAuthorization().RequireRateLimiting("tenant-api");
        ContentMetadataEndpoints.Map(g);
        ContentTranslationEndpoints.Map(g);
        ContentWorkflowEndpoints.Map(g);
        ContentStructureEndpoints.Map(g);
        ContentRightsEndpoints.Map(g);
        g.MapPost("/brands", CreateBrand);
        g.MapPost("/brands/{brand:guid}/centers/{center:guid}", BindCenter);
        g.MapPost("/contents", CreateContent);
        g.MapPost("/contents/{content:guid}/publish/{center:guid}", Publish);
        g.MapGet("/centers/{center:guid}/catalog", Catalog);
        OnDemandCatalogEndpoints.Map(g);
    }

    private static Task<bool> Own(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    public sealed record BrandRequest(string Name, string Slug);
    private static async Task<IResult> CreateBrand(Guid tenant, BrandRequest input, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 ||
            string.IsNullOrWhiteSpace(input.Slug) || input.Slug.Length > 100 ||
            input.Slug.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return Results.BadRequest();
        var slug = input.Slug.ToLowerInvariant();
        if (await db.Brands.AnyAsync(x => x.TenantId == tenant && x.Slug == slug, ct)) return Results.Conflict();
        var row = new Brand { TenantId = tenant, Name = input.Name.Trim(), Slug = slug };
        db.Brands.Add(row); await db.SaveChangesAsync(ct); return Results.Ok(new { row.Id });
    }

    private static async Task<IResult> BindCenter(Guid tenant, Guid brand, Guid center, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await access.Centers(user, tenant, true).AnyAsync(x => x.PublicId == center, ct) ||
            !await db.Brands.AnyAsync(x => x.TenantId == tenant && x.Id == brand && x.Active, ct)) return Results.NotFound();
        if (await db.BrandCenters.AnyAsync(x => x.TenantId == tenant && x.BrandId == brand && x.CenterId == center, ct))
            return Results.NoContent();
        db.BrandCenters.Add(new BrandCenter { TenantId = tenant, BrandId = brand, CenterId = center });
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }

    public sealed record ContentRequest(string Title, string Description, string Kind, string Structure,
        string MediaKind, string Language, long? DurationMilliseconds, bool ClassroomPrivate=false);
    private static async Task<IResult> CreateContent(Guid tenant, ContentRequest input, LibraryDbContext db,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await permissions.AllowsAsync(user, tenant, TenantPermissions.ContentCreate, null, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 300 || input.Description is null ||
            input.Description.Length > 4000 || string.IsNullOrWhiteSpace(input.Kind) || input.Kind.Length > 40 ||
            input.Structure is not ("Single" or "Series" or "Season" or "Episode" or "Collection") ||
            input.MediaKind is not ("Audio" or "Video" or "Image" or "Mixed") ||
            string.IsNullOrWhiteSpace(input.Language) || input.Language.Length > 15 || input.DurationMilliseconds is < 0)
            return Results.BadRequest();
        if(input.ClassroomPrivate && (!string.Equals(input.MediaKind, "Video", StringComparison.Ordinal) || !await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentPublish,null,ct)))return Results.BadRequest();
        var row = new LibraryContent { ClassroomPrivate=input.ClassroomPrivate,TenantId = tenant, Title = input.Title.Trim(), Description = input.Description,
            Kind = input.Kind, Structure = input.Structure, MediaKind = input.MediaKind, Language = input.Language,
            DurationMilliseconds = input.DurationMilliseconds, CreatedUtc = DateTimeOffset.UtcNow };
        db.Contents.Add(row); await db.SaveChangesAsync(ct); return Results.Ok(new { row.Id, row.RowVersion });
    }

    public sealed record PublishRequest(DateTimeOffset StartUtc, DateTimeOffset? EndUtc);
    private static async Task<IResult> Publish(Guid tenant, Guid content, Guid center, PublishRequest input,
        LibraryDbContext db, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await permissions.AllowsAsync(user, tenant, TenantPermissions.ContentPublish, center, ct)) return Results.NotFound();
        if (input.EndUtc <= input.StartUtc) return Results.BadRequest();
        var row = await db.Contents.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == content, ct);
        if (row is null) return Results.NotFound();
        if (row.ClassroomPrivate) return Results.Conflict("Private classroom content cannot enter general publication.");
        if (row.Status is not ("Approved" or "Published")) return Results.Conflict("Content must be approved first.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (!await db.Rights.AnyAsync(r => r.TenantId == tenant && r.ContentId == content &&
            r.AllowOnDemand && r.ValidFromUtc <= input.StartUtc &&
            (r.ValidUntilUtc == null || (input.EndUtc != null && input.EndUtc <= r.ValidUntilUtc)),ct))
            return Results.Conflict("Publication must fit the licensed on-demand period.");
        var publication = await db.Publications.SingleOrDefaultAsync(x => x.TenantId == tenant && x.ContentId == content && x.CenterId == center, ct);
        if (publication is null)
        {
            publication = new LibraryPublication { TenantId = tenant, ContentId = content, CenterId = center };
            db.Publications.Add(publication);
        }
        publication.StartUtc = input.StartUtc.ToUniversalTime(); publication.EndUtc = input.EndUtc?.ToUniversalTime();
        publication.Enabled = true; row.Status = "Published";
        await ContentWorkflowService.RecordAsync(db,row,long.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value,System.Globalization.CultureInfo.InvariantCulture),"Publish","",ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.NoContent();
    }

    private static async Task<IResult> Catalog(Guid tenant, Guid center, LibraryDbContext db, TenantAccess access,
        ClaimsPrincipal user, HttpContext http, CancellationToken ct, int page = 1, int size = 25)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        if (!await access.Centers(user, tenant).AnyAsync(x => x.PublicId == center, ct)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(await OnDemandCatalogEndpoints.Licensed(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()))
            .OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id).Skip((page-1)*size).Take(size)
            .Select(x => new { x.Id, x.Title, x.Description, x.Kind, x.Structure, x.MediaKind, x.Language, x.DurationMilliseconds }).ToListAsync(ct));
    }
}
