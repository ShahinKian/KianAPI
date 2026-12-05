#nullable enable
using System.Globalization;

namespace Kian.Core.Globalization;

public static class LocalePolicy
{
    public static string? CanonicalCulture(string? value)
    {
        if(string.IsNullOrWhiteSpace(value) || value.Length>64 ||
            value.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='-')) return null;
        try
        {
            var culture=CultureInfo.GetCultureInfo(value);
            return culture.Name.Length>0 && CultureInfo.GetCultures(CultureTypes.AllCultures)
                .Any(x=>string.Equals(x.Name,culture.Name,StringComparison.OrdinalIgnoreCase))?culture.Name:null;
        }
        catch(CultureNotFoundException) { return null; }
    }

    public static string Resolve(string? requested,IReadOnlyCollection<string> supported,string fallback)
    {
        var name=CanonicalCulture(requested);
        if(name is null) return fallback;
        var culture=CultureInfo.GetCultureInfo(name);
        while(culture.Name.Length>0)
        {
            var match=supported.FirstOrDefault(x=>string.Equals(x,culture.Name,StringComparison.OrdinalIgnoreCase));
            if(match is not null) return match;
            culture=culture.Parent;
        }
        return fallback;
    }

    public static string? Match(string? requested,IReadOnlyCollection<string> supported)
    {
        var resolved=Resolve(requested,supported,"");
        return resolved.Length==0?null:resolved;
    }
    public static string Negotiate(string? preference,IEnumerable<string> requested,IReadOnlyCollection<string> supported,string fallback)
    {
        var match=Match(preference,supported);
        if(match is not null) return match;
        foreach(var candidate in requested.Take(16))
        {
            match=Match(candidate,supported);
            if(match is not null) return match;
        }
        return fallback;
    }
    public static string Direction(string culture)=>CultureInfo.GetCultureInfo(culture).TextInfo.IsRightToLeft?"rtl":"ltr";
    public static bool ValidCurrency(string? value)=>value is {Length:3} && value.All(c=>c is >= 'A' and <= 'Z') &&
        CultureInfo.GetCultures(CultureTypes.SpecificCultures).Any(c=>
        {
            try { return new RegionInfo(c.Name).ISOCurrencySymbol==value; }
            catch(ArgumentException) { return false; }
        });
    public static bool ValidTimeZone(string? value)=>value is {Length:>0 and <=100} &&
        (value=="UTC" || TimeZoneInfo.TryConvertIanaIdToWindowsId(value,out _)) &&
        TimeZoneInfo.TryFindSystemTimeZoneById(value,out _);
    public static bool ValidCalendar(string? value)=>value is "Gregorian" or "Persian" or "Hijri";
}
