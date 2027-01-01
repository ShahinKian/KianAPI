#nullable enable
using System.Text.Json;
using Kian.Core.Globalization;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record MediaTrack(int Index,string Kind,string Language,bool Default,
    bool Original=false,bool Dubbed=false,bool AudioDescription=false,bool HearingImpaired=false,bool Forced=false)
{
    // Common ISO 639-2 aliases emitted by containers; unknown tags remain und.
    private static readonly Dictionary<string,string> Aliases=new(StringComparer.OrdinalIgnoreCase)
    {
        ["fas"]="fa",["per"]="fa",["eng"]="en",["deu"]="de",["ger"]="de",["ara"]="ar",
        ["fra"]="fr",["fre"]="fr",["tur"]="tr",["spa"]="es",["rus"]="ru",["zho"]="zh",
        ["chi"]="zh",["jpn"]="ja",["hin"]="hi",["urd"]="ur",["ita"]="it",["por"]="pt",
        ["kor"]="ko",["nld"]="nl",["dut"]="nl",["kur"]="ku"
    };
    public static string NormalizeLanguage(string? value)
    {
        if(string.IsNullOrWhiteSpace(value) || value.Length>64) return "und";
        if(Aliases.TryGetValue(value,out var alias)) value=alias;
        return LocalePolicy.CanonicalCulture(value)??"und";
    }
    private static string? Text(JsonElement obj,string name)=>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(name,out var val) && val.ValueKind==JsonValueKind.String
            ?val.GetString():null;
    private static bool Flag(JsonElement obj,string name)=>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(name,out var val) &&
        val.ValueKind==JsonValueKind.Number && val.TryGetInt32(out var n) && n==1;
    public static IReadOnlyList<MediaTrack> Read(JsonElement[] streams)
    {
        var tracks=new List<MediaTrack>();
        var seen=new HashSet<int>();
        foreach(var stream in streams)
        {
            if(stream.ValueKind!=JsonValueKind.Object || !stream.TryGetProperty("index",out var index) ||
                index.ValueKind!=JsonValueKind.Number || !index.TryGetInt32(out var number) || number<0) continue;
            var kind=Text(stream,"codec_type");
            if(kind is not ("audio" or "subtitle")) continue;
            if(string.Equals(kind, "subtitle", StringComparison.Ordinal) && Text(stream,"codec_name") is not ("subrip" or "mov_text" or "webvtt" or "ass" or "ssa")) continue;
            if(!seen.Add(number)) throw new InvalidDataException("Duplicate media stream index.");
            stream.TryGetProperty("tags",out var tags);
            stream.TryGetProperty("disposition",out var disposition);
            tracks.Add(new MediaTrack(number,kind,NormalizeLanguage(Text(tags,"language")),Flag(disposition,"default"),
                Flag(disposition,"original"),Flag(disposition,"dub"),string.Equals(kind, "audio", StringComparison.Ordinal) && Flag(disposition,"visual_impaired"),
                string.Equals(kind, "subtitle", StringComparison.Ordinal) && Flag(disposition,"hearing_impaired"),string.Equals(kind, "subtitle", StringComparison.Ordinal) && Flag(disposition,"forced")));
        }
        return tracks.OrderByDescending(x=>x.Default).ThenBy(x=>x.Index).ToArray();
    }
    public string HlsCharacteristics
    {
        get
        {
            if(AudioDescription)return ",CHARACTERISTICS=\"public.accessibility.describes-video\"";
            return HearingImpaired?",CHARACTERISTICS=\"public.accessibility.transcribes-spoken-dialog,public.accessibility.describes-music-and-sound\"":"";
        }
    }
}
