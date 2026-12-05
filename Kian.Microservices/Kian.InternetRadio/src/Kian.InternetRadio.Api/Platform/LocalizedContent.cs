#nullable enable
using System.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Apply only to an already authorized content query. Never use as an access gate.
internal static class LocalizedContent
{
    internal sealed record View(Guid Id,string Title,string Description,string Kind,string Structure,
        string MediaKind,string Language,long? DurationMilliseconds,DateTimeOffset CreatedUtc,string? TranslationCulture);
    private static string[] Candidates(HttpContext http)
    {
        if(http.Items["Kian.ResolvedCulture"] is not string selected) return [];
        var result=new List<string>();
        var culture=CultureInfo.GetCultureInfo(selected);
        while(culture.Name.Length>0 && result.Count<8)
        {
            result.Add(culture.Name);
            culture=culture.Parent;
        }
        return result.ToArray();
    }
    internal static IQueryable<View> Project(LibraryDbContext db,IQueryable<LibraryContent> authorized,HttpContext http)
    {
        var candidates=Candidates(http);
        // Prefer most specific culture; parent names are shorter than their descendants.
        return from c in authorized
            let translation=db.ContentTranslations.AsNoTracking()
                .Where(t=>t.TenantId==c.TenantId && t.ContentId==c.Id && candidates.Contains(t.Culture))
                .OrderByDescending(t=>t.Culture.Length).ThenBy(t=>t.Culture).FirstOrDefault()
            select new View(c.Id,translation==null?c.Title:translation.Title,
                translation==null?c.Description:translation.Description,c.Kind,c.Structure,c.MediaKind,
                c.Language,c.DurationMilliseconds,c.CreatedUtc,translation==null?null:translation.Culture);
    }
    internal static IQueryable<CategoryView> Categories(LibraryDbContext db,IQueryable<ContentCategory> authorized,HttpContext http)
    {
        var candidates=Candidates(http);
        return from c in authorized
            let translation=db.CategoryTranslations.AsNoTracking()
                .Where(t=>t.TenantId==c.TenantId && t.CategoryId==c.Id && candidates.Contains(t.Culture))
                .OrderByDescending(t=>t.Culture.Length).ThenBy(t=>t.Culture).FirstOrDefault()
            select new CategoryView(c.Id,translation==null?c.Name:translation.Name,c.Slug,
                translation==null?null:translation.Culture);
    }
    internal sealed record CategoryView(Guid Id,string Name,string Slug,string? TranslationCulture);
}
