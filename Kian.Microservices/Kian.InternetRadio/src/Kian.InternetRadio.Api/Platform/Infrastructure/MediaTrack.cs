using System.Text.Json;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record MediaTrack(int Index,string Kind,string Language,bool Default)
{
    public static IReadOnlyList<MediaTrack> Read(JsonElement[] streams)
    {
        var tracks=new List<MediaTrack>();
        foreach(var stream in streams)
        {
            if (!stream.TryGetProperty("index",out var index) || !index.TryGetInt32(out var number) || number<0) continue;
            var kind=stream.GetProperty("codec_type").GetString();
            if (kind is not ("audio" or "subtitle")) continue;
            if (kind=="subtitle" && (!stream.TryGetProperty("codec_name",out var codec) ||
                codec.GetString() is not ("subrip" or "mov_text" or "webvtt" or "ass" or "ssa"))) continue;
            var language="und";
            if (stream.TryGetProperty("tags",out var tags) && tags.TryGetProperty("language",out var lang))
            {
                var value=lang.GetString()?.ToLowerInvariant();
                if (value is { Length: >=2 and <=8 } && value.All(c=>char.IsAsciiLetter(c)||c=='-')) language=value;
            }
            var isDefault=stream.TryGetProperty("disposition",out var disposition) &&
                disposition.TryGetProperty("default",out var flag) && flag.TryGetInt32(out var d) && d==1;
            tracks.Add(new MediaTrack(number,kind,language,isDefault));
        }
        return tracks.OrderByDescending(x=>x.Default).ThenBy(x=>x.Index).ToArray();
    }
}
