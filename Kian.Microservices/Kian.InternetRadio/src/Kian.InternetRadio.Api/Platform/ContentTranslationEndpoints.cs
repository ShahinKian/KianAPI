#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentTranslationEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/contents/{id:guid}/translations",ReadContent);
        group.MapPut("/contents/{id:guid}/translations/{culture}",SaveContent);
        group.MapGet("/categories/{id:guid}/translations",ReadCategory);
        group.MapPut("/categories/{id:guid}/translations/{culture}",SaveCategory);
        group.MapGet("/people/{id:guid}/translations",ReadPerson);
        group.MapPut("/people/{id:guid}/translations/{culture}",SavePerson);
    }
    private static Task<bool> Allowed(TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentMetadata,null,ct);
    private static bool Valid(string? value,int max,bool required=false)=>value is not null && value.Length<=max &&
        (!required || !string.IsNullOrWhiteSpace(value));
    private static bool VersionMatches(byte[]? current,byte[]? supplied)=>current is null?supplied is null:
        supplied is not null && supplied.Length==8 && current.SequenceEqual(supplied);

    public sealed record ContentRequest(string Title, string Description, string SeoTitle, string SeoDescription,byte[]? RowVersion);
    private static async Task<IResult> ReadContent(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        if(!await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var rows=await db.ContentTranslations.AsNoTracking().Where(x=>x.TenantId==tenant && x.ContentId==id)
            .OrderBy(x=>x.Culture).Take(32).Select(x=>new {x.Culture,x.Title,x.Description,x.SeoTitle,x.SeoDescription,x.UpdatedUtc,x.RowVersion}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(rows);
    }
    private static async Task<IResult> SaveContent(Guid tenant,Guid id,string culture,ContentRequest input,LibraryDbContext db,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || !Valid(input.Title,300,true) || !Valid(input.Description,4000) || !Valid(input.SeoTitle,300) || !Valid(input.SeoDescription,500) ||
            (input.RowVersion is not null && input.RowVersion.Length!=8)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await db.Contents.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(parent is null) return LocalizedProblem.Error("not_found",Results.NotFound());
        if(!string.Equals(parent.Status, "Draft", StringComparison.Ordinal)) return LocalizedProblem.Error("content_draft_required",Results.Conflict("Content must be draft."));
        var query=db.ContentTranslations.Where(x=>x.TenantId==tenant && x.ContentId==id);
        var row=await query.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(!VersionMatches(row?.RowVersion,input.RowVersion)) return LocalizedProblem.Error("version_conflict",Results.Conflict());
        if(row is null)
        {
            if(await query.CountAsync(ct)>=32) return LocalizedProblem.Error("translation_limit",Results.Conflict("Translation limit reached."));
            row=new LibraryContentTranslation{TenantId=tenant,ContentId=id,Culture=canonical};
            db.ContentTranslations.Add(row);
        }
        row.Title=input.Title.Trim();
        row.Description=input.Description;
        row.SeoTitle=input.SeoTitle;
        row.SeoDescription=input.SeoDescription;
        row.UpdatedUtc=DateTimeOffset.UtcNow;
        db.Entry(parent).Property(x=>x.Title).IsModified=true;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        return Results.Ok(new {row.Culture,row.RowVersion,row.UpdatedUtc});
    }

    public sealed record CategoryRequest(string Name,byte[]? RowVersion);
    private static async Task<IResult> ReadCategory(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        if(!await db.Categories.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var rows=await db.CategoryTranslations.AsNoTracking().Where(x=>x.TenantId==tenant && x.CategoryId==id)
            .OrderBy(x=>x.Culture).Take(32).Select(x=>new {x.Culture,x.Name,x.UpdatedUtc,x.RowVersion}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(rows);
    }
    private static async Task<IResult> SaveCategory(Guid tenant,Guid id,string culture,CategoryRequest input,LibraryDbContext db,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || !Valid(input.Name,200,true) ||
            (input.RowVersion is not null && input.RowVersion.Length!=8)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Categories.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var query=db.CategoryTranslations.Where(x=>x.TenantId==tenant && x.CategoryId==id);
        var row=await query.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(!VersionMatches(row?.RowVersion,input.RowVersion)) return LocalizedProblem.Error("version_conflict",Results.Conflict());
        if(row is null)
        {
            if(await query.CountAsync(ct)>=32) return LocalizedProblem.Error("translation_limit",Results.Conflict("Translation limit reached."));
            row=new ContentCategoryTranslation{TenantId=tenant,CategoryId=id,Culture=canonical};
            db.CategoryTranslations.Add(row);
        }
        row.Name=input.Name.Trim();
        row.UpdatedUtc=DateTimeOffset.UtcNow;
        
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        return Results.Ok(new {row.Culture,row.RowVersion,row.UpdatedUtc});
    }

    public sealed record PersonRequest(string Name, string Biography,byte[]? RowVersion);
    private static async Task<IResult> ReadPerson(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        if(!await db.People.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var rows=await db.PersonTranslations.AsNoTracking().Where(x=>x.TenantId==tenant && x.PersonId==id)
            .OrderBy(x=>x.Culture).Take(32).Select(x=>new {x.Culture,x.Name,x.Biography,x.UpdatedUtc,x.RowVersion}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(rows);
    }
    private static async Task<IResult> SavePerson(Guid tenant,Guid id,string culture,PersonRequest input,LibraryDbContext db,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || !Valid(input.Name,200,true) || !Valid(input.Biography,2000) ||
            (input.RowVersion is not null && input.RowVersion.Length!=8)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.People.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var query=db.PersonTranslations.Where(x=>x.TenantId==tenant && x.PersonId==id);
        var row=await query.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(!VersionMatches(row?.RowVersion,input.RowVersion)) return LocalizedProblem.Error("version_conflict",Results.Conflict());
        if(row is null)
        {
            if(await query.CountAsync(ct)>=32) return LocalizedProblem.Error("translation_limit",Results.Conflict("Translation limit reached."));
            row=new ContentPersonTranslation{TenantId=tenant,PersonId=id,Culture=canonical};
            db.PersonTranslations.Add(row);
        }
        row.Name=input.Name.Trim();
        row.Biography=input.Biography;
        row.UpdatedUtc=DateTimeOffset.UtcNow;
        
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        return Results.Ok(new {row.Culture,row.RowVersion,row.UpdatedUtc});
    }
}
