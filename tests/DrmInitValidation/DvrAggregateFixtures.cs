using Kian.InternetRadio.Api.Platform;
internal static class DvrAggregateFixtures
{
    internal static void Run()
    {
        const string text="#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:2\n#EXT-X-MEDIA-SEQUENCE:0\n#EXTINF:2.0,\na0_seg000000.ts\n#EXTINF:2.0,\na0_seg000001.ts\n#EXTINF:1.5,\na0_seg000002.ts\n#EXT-X-ENDLIST\n";
        var segments=DvrAggregateManifest.Parse(text,"Audio")??throw new Exception("Valid DVR manifest refused.");
        if(DvrAggregateManifest.Parse(text,"Video")!=null || DvrAggregateManifest.Parse(text.Replace("a0_seg000001.ts","../a0_seg000001.ts"),"Audio")!=null ||
            DvrAggregateManifest.Parse(text.Replace("#EXT-X-ENDLIST",""),"Audio")!=null ||
            DvrAggregateManifest.Parse(text.Replace("#EXTINF:2.0,","#EXT-X-KEY:METHOD=NONE\n#EXTINF:2.0,"),"Audio")!=null ||
            DvrAggregateManifest.Parse(text.Replace("a0_seg000001.ts","a0_seg000000.ts"),"Audio")!=null)throw new Exception("Unsafe DVR manifest accepted.");
        var n=DateTimeOffset.UtcNow;var a=new DvrAggregateManifest.Recording(Guid.NewGuid(),n.AddSeconds(-30),segments);
        var b=new DvrAggregateManifest.Recording(Guid.NewGuid(),n,segments);
        var result=DvrAggregateManifest.Build([b,a])??throw new Exception("Aggregate refused.");
        if(!result.Contains("#EXT-X-DISCONTINUITY\n") || !result.Contains(a.Id.ToString("D")+"/a0_seg000000.ts") ||
            result.IndexOf(a.Id.ToString("D"),StringComparison.Ordinal)>result.IndexOf(b.Id.ToString("D"),StringComparison.Ordinal) ||
            DvrAggregateManifest.Build([a,a])!=null)throw new Exception("Aggregate identity or discontinuity.");
        Console.WriteLine("DVR aggregate manifest fixtures passed.");
    }
}
