#nullable enable
using System.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Apply only to an already authorized content query. Never use as an access gate.
internal static class LocalizedContent
{
    internal sealed class View
    {
        public Guid Id {get;init;}
        public string Title {get;init;}="";
        public string Description {get;init;}="";
        public string Kind {get;init;}="";
        public string Structure {get;init;}="";
        public string MediaKind {get;init;}="";
        public string Language {get;init;}="";
        public long? DurationMilliseconds {get;init;}
        public DateTimeOffset CreatedUtc {get;init;}
        public string? TranslationCulture {get;init;}
    }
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
            select new View
            {
                Id=c.Id,Title=translation==null?c.Title:translation.Title,
                Description=translation==null?c.Description:translation.Description,
                Kind=c.Kind,Structure=c.Structure,MediaKind=c.MediaKind,Language=c.Language,
                DurationMilliseconds=c.DurationMilliseconds,CreatedUtc=c.CreatedUtc,
                TranslationCulture=translation==null?null:translation.Culture
            };
    }
    internal static IQueryable<CategoryView> Categories(LibraryDbContext db,IQueryable<ContentCategory> authorized,HttpContext http)
    {
        var candidates=Candidates(http);
        return from c in authorized
            let translation=db.CategoryTranslations.AsNoTracking()
                .Where(t=>t.TenantId==c.TenantId && t.CategoryId==c.Id && candidates.Contains(t.Culture))
                .OrderByDescending(t=>t.Culture.Length).ThenBy(t=>t.Culture).FirstOrDefault()
            select new CategoryView
            {
                Id=c.Id,Name=translation==null?c.Name:translation.Name,Slug=c.Slug,
                TranslationCulture=translation==null?null:translation.Culture
            };
    }
    internal sealed class CategoryView
    {
        public Guid Id {get;init;}
        public string Name {get;init;}="";
        public string Slug {get;init;}="";
        public string? TranslationCulture {get;init;}
    }
}
