#nullable enable
using System.Text.Json;
using Kian.InternetRadio.Api.Platform.Infrastructure;
internal static class MediaTrackFixtures
{
    public static void Run()
    {
        static void Check(bool ok){if(!ok)throw new InvalidOperationException("Media track fixture failed.");}
        using var doc=JsonDocument.Parse("""
        [{"index":0,"codec_type":"video"},{"index":1,"codec_type":"audio","tags":{"language":"per"},"disposition":{"original":1,"default":1}},
        {"index":2,"codec_type":"audio","tags":{"language":"eng"},"disposition":{"dub":1,"visual_impaired":1}},
        {"index":3,"codec_type":"subtitle","codec_name":"subrip","tags":{"language":"deu"},"disposition":{"forced":1,"hearing_impaired":1}},
        {"index":4,"codec_type":"subtitle","codec_name":"hdmv_pgs_subtitle"},
        {"index":5,"codec_type":"audio","tags":{"language":"bad\"tag"}}, {"index":"invalid"},null]
        """);
        var rows=MediaTrack.Read(doc.RootElement.EnumerateArray().ToArray());
        Check(rows.Count==4);
        Check(rows[0].Index==1 && rows[0].Language=="fa" && rows[0].Original && rows[0].Default);
        Check(rows[1].Language=="en" && rows[1].Dubbed && rows[1].AudioDescription);
        Check(rows[1].HlsCharacteristics.Contains("describes-video"));
        Check(rows[2].Language=="de" && rows[2].Forced && rows[2].HearingImpaired);
        Check(rows[2].HlsCharacteristics.Contains("describes-music-and-sound"));
        Check(rows[3].Language=="und");
        Check(MediaTrack.NormalizeLanguage("zh-Hant")=="zh-Hant");
        using var duplicate=JsonDocument.Parse("""[{"index":1,"codec_type":"audio"},{"index":1,"codec_type":"audio"}]""");
        try {MediaTrack.Read(duplicate.RootElement.EnumerateArray().ToArray());throw new Exception("Duplicate accepted.");}
        catch(InvalidDataException){}
        Console.WriteLine("Media track fixtures passed.");
    }
}
