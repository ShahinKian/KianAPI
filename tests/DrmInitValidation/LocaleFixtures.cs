#nullable enable
using Kian.Core.Globalization;
internal static class LocaleFixtures
{
    public static void Run()
    {
        static void Check(bool value) {if(!value) throw new InvalidOperationException("Locale fixture failed.");}
        string[] supported=["fa-IR","en","de-DE","ar-SA"];
        Check(LocalePolicy.CanonicalCulture("FA-ir")=="fa-IR");
        Check(LocalePolicy.CanonicalCulture("../en")==null);
        Check(LocalePolicy.CanonicalCulture("")==null);
        Check(LocalePolicy.Resolve("en-GB",supported,"fa-IR")=="en");
        Check(LocalePolicy.Resolve("fr-FR",supported,"fa-IR")=="fa-IR");
        Check(LocalePolicy.Negotiate("de-DE",["ar-SA"],supported,"fa-IR")=="de-DE");
        Check(LocalePolicy.Negotiate("fr-FR",["fr-FR","ar-SA"],supported,"fa-IR")=="ar-SA");
        Check(LocalePolicy.Negotiate(null,["*"],supported,"fa-IR")=="fa-IR");
        Check(LocalePolicy.Direction("fa-IR")=="rtl");
        Check(LocalePolicy.Direction("de-DE")=="ltr");
        Check(LocalePolicy.ValidCurrency("EUR") && !LocalePolicy.ValidCurrency("ZZZ"));
        Check(LocalePolicy.ValidTimeZone("Europe/Berlin") && !LocalePolicy.ValidTimeZone("invalid/zone"));
        Check(LocalePolicy.ValidCalendar("Persian") && !LocalePolicy.ValidCalendar("invalid"));
        Console.WriteLine("Locale policy fixtures passed.");
    }
}
