using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PortalEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/portal").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPut("/", Configure);
        g.MapGet("/", ReadSettings);
        g.MapGet("/pages", ListPages);
        g.MapGet("/domains", ListDomains);
        g.MapDelete("/domains/{domain:guid}", RemoveDomain).RequireAuthorization("PlatformAdmin");
        g.MapPut("/pages/{slug}", SavePage);
        g.MapPost("/domains", AddDomain).RequireAuthorization("PlatformAdmin");
        g.MapPut("/domains/{domain:guid}/verified", VerifyDomain).RequireAuthorization("PlatformAdmin");
        app.MapGet("/api/v1/portal/resolve", Resolve).AllowAnonymous();
    }

    private static Task<bool> Own(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    // Public theme is a fixed set of opaque hex colors; never expose arbitrary CSS or URLs.
    internal static Dictionary<string,string> SafeTheme(string json)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        using var doc=JsonDocument.Parse(json);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object)return result;
        foreach(var name in new[]{"primary","secondary","accent","background","foreground"})
            if(doc.RootElement.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String&&
                v.GetString() is {Length:7} color&&color[0]=='#'&&color.Skip(1).All(char.IsAsciiHexDigit))
                result[name]=color;
        return result;
    }

    private static bool ValidSlug(string slug) => slug.Length is > 0 and <= 100 &&
        slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static async Task<IResult> ReadSettings(Guid tenant,PortalDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Own(access,user,tenant,ct))return Results.NotFound();
        var row=await db.Portals.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        return row is null?Results.NotFound():Results.Ok(new{row.Title,row.LogoKey,row.SeoDescription,theme=JsonSerializer.Deserialize<JsonElement>(row.ThemeJson),row.RowVersion});
    }
    private static async Task<IResult> ListPages(Guid tenant,PortalDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Own(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var rows=await db.Pages.AsNoTracking().Where(x=>x.TenantId==tenant).OrderBy(x=>x.Slug).Skip((page-1)*size).Take(size).ToListAsync(ct);
        return Results.Ok(new{items=rows.Select(x=>new{x.Id,x.Slug,x.Title,x.Published,layout=JsonSerializer.Deserialize<JsonElement>(x.LayoutJson)}),page,size});
    }
    private static async Task<IResult> ListDomains(Guid tenant,PortalDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Own(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var items=await db.Domains.AsNoTracking().Where(x=>x.TenantId==tenant).OrderBy(x=>x.Host).Skip((page-1)*size).Take(size).Select(x=>new{x.Id,x.Host,x.Verified,x.CreatedUtc}).ToListAsync(ct);
        return Results.Ok(new{items,page,size});
    }
    private static async Task<IResult> RemoveDomain(Guid tenant,Guid domain,PortalDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Own(access,user,tenant,ct))return Results.NotFound();
        var count=await db.Domains.Where(x=>x.TenantId==tenant&&x.Id==domain).ExecuteDeleteAsync(ct);
        return count==0?Results.NotFound():Results.NoContent();
    }
    public sealed record PortalRequest(string Title, string LogoKey, JsonElement Theme, string SeoDescription,byte[]? RowVersion=null);
    private static async Task<IResult> Configure(Guid tenant, PortalRequest input, PortalDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200 || input.LogoKey is null ||
            input.LogoKey.Length > 500 || input.SeoDescription is null || input.SeoDescription.Length > 500 ||
            input.Theme.ValueKind != JsonValueKind.Object) return Results.BadRequest();
        if (input.LogoKey.Length > 0 && (!input.LogoKey.StartsWith($"tenants/{tenant:D}/", StringComparison.Ordinal) ||
            input.LogoKey.Contains("..", StringComparison.Ordinal) || input.LogoKey.Contains('\\'))) return Results.BadRequest();
        var theme = input.Theme.GetRawText();
        if (theme.Length > 16000) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row = await db.Portals.SingleOrDefaultAsync(x => x.TenantId == tenant, ct);
        if (row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row = new TenantPortal { TenantId = tenant }; db.Portals.Add(row);
        }
        else if(input.RowVersion is not {Length:8}||!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Title = input.Title; row.LogoKey = input.LogoKey; row.ThemeJson = theme; row.SeoDescription = input.SeoDescription;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.RowVersion});
    }

    public sealed record PageRequest(string Title, JsonElement Layout, bool Published);
    private static async Task<IResult> SavePage(Guid tenant, string slug, PageRequest input, PortalDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access, user, tenant, ct) || !await db.Portals.AnyAsync(x => x.TenantId == tenant, ct)) return Results.NotFound();
        if (!ValidSlug(slug) || string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200 ||
            input.Layout.ValueKind != JsonValueKind.Array || input.Layout.GetArrayLength() > 100) return Results.BadRequest();
        var layout = input.Layout.GetRawText(); if (layout.Length > 64000) return Results.BadRequest();
        // Clients render only a fixed component allowlist, never arbitrary markup or scripts.
        foreach (var section in input.Layout.EnumerateArray())
            if (section.ValueKind != JsonValueKind.Object || !section.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String || type.GetString() is not ("Hero" or "Catalog" or "Live" or "Text" or "Banner"))
                return Results.BadRequest("Unsupported layout section.");
        slug = slug.ToLowerInvariant();
        var row = await db.Pages.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Slug == slug, ct);
        if (row is null) { row = new PortalPage { TenantId = tenant, Slug = slug }; db.Pages.Add(row); }
        row.Title = input.Title; row.LayoutJson = layout; row.Published = input.Published;
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }

    private static string? NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 253) return null;
        var normalized = host.Trim().TrimEnd('.').ToLowerInvariant();
        return Uri.CheckHostName(normalized) == UriHostNameType.Dns && normalized.Contains('.') &&
            normalized.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '.') ? normalized : null;
    }
    public sealed record DomainRequest(string Host);
    private static async Task<IResult> AddDomain(Guid tenant, DomainRequest input, PortalDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access, user, tenant, ct) || !await db.Portals.AnyAsync(x => x.TenantId == tenant, ct)) return Results.NotFound();
        var host = NormalizeHost(input.Host);
        if (host is null) return Results.BadRequest();
        if (await db.Domains.AnyAsync(x => x.Host == host, ct)) return Results.Conflict();
        var row = new PortalDomain { TenantId = tenant, Host = host, CreatedUtc = DateTimeOffset.UtcNow };
        db.Domains.Add(row); try{await db.SaveChangesAsync(ct);}catch(DbUpdateException){return Results.Conflict();} return Results.Ok(new { row.Id, row.Verified });
    }
    // Administrator must verify DNS ownership externally before marking the record verified.
    private static async Task<IResult> VerifyDomain(Guid tenant, Guid domain, PortalDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access, user, tenant, ct)) return Results.NotFound();
        var n = await db.Domains.Where(x => x.TenantId == tenant && x.Id == domain)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Verified, true), ct);
        return n == 0 ? Results.NotFound() : Results.NoContent();
    }
    private static async Task<IResult> Resolve(string host, PortalDbContext db, RadioDbContext radio, HttpContext http,CancellationToken ct, string slug = "home")
    {
        http.Response.Headers.CacheControl="no-store";
        var normalized = NormalizeHost(host);
        if (normalized is null || !ValidSlug(slug)) return Results.BadRequest();
        var domain = await db.Domains.AsNoTracking().SingleOrDefaultAsync(x => x.Host == normalized && x.Verified, ct);
        if (domain is null || !await radio.Companies.AnyAsync(x => x.PublicId == domain.TenantId && x.IsActive && !x.IsDeleted &&
            ((x.ModuleMask ?? TenantModulePolicy.All) & TenantModulePolicy.Portal) != 0, ct))
            return Results.NotFound();
        var portal = await db.Portals.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == domain.TenantId, ct);
        if(portal is null)return Results.NotFound();
        var page = await db.Pages.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == domain.TenantId && x.Slug == slug.ToLowerInvariant() && x.Published, ct);
        if (page is null) return Results.NotFound();
        return Results.Ok(new { portal.TenantId, portal.Title, portal.LogoKey, portal.SeoDescription,
            theme = SafeTheme(portal.ThemeJson), page = new { page.Title, page.Slug,
            layout = JsonSerializer.Deserialize<JsonElement>(page.LayoutJson) } });
    }
}
