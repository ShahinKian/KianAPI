#nullable enable
using System.Globalization;
using Kian.Core.Globalization;
internal static class ApiMessageFixtures
{
    public static void Run()
    {
        static void Check(bool value) {if(!value) throw new InvalidOperationException("API message fixture failed.");}
        string[] locales=["en-US","fa-IR","de-DE","ar-SA","fr-FR","tr-TR"];
        string[] codes=["invalid_request","not_found","conflict","version_conflict","culture_not_enabled","content_draft_required","translation_limit"];
        foreach(var code in codes)
        {
            var baseline=ApiMessageCatalog.Resolve(code,CultureInfo.GetCultureInfo("en"));
            var messages=new HashSet<string>();
            foreach(var locale in locales)
            {
                var message=ApiMessageCatalog.Resolve(code,CultureInfo.GetCultureInfo(locale));
                Check(message.Code==code && message.Status==baseline.Status && message.Culture==locale[..2] && !string.IsNullOrWhiteSpace(message.Message));
                messages.Add(message.Message);
            }
            Check(messages.Count==locales.Length);
            Check(ApiMessageCatalog.Resolve(code,CultureInfo.GetCultureInfo("ja-JP"))==baseline);
        }
        try { ApiMessageCatalog.Resolve("unknown",CultureInfo.InvariantCulture); throw new InvalidOperationException("Unknown code accepted."); }
        catch(ArgumentOutOfRangeException) { }
        Console.WriteLine("API message catalog fixtures passed.");
    }
}
