using Kian.InternetRadio.Api.Platform;
internal static class AudienceReplayFixtures
{
    internal static void Run()
    {
        var now=DateTimeOffset.UtcNow;
        if(!AudienceReplayPolicy.Eligible(true,true,true,false,60) ||
            AudienceReplayPolicy.Eligible(true,true,true,true,60) ||
            AudienceReplayPolicy.Eligible(true,true,false,false,60) ||
            AudienceReplayPolicy.Eligible(true,true,true,false,0))throw new Exception("Replay channel policy.");
        if(!AudienceReplayPolicy.WithinWindow(now.AddSeconds(-30),now.AddSeconds(-20),now.AddSeconds(10),now,60) ||
            AudienceReplayPolicy.WithinWindow(now.AddSeconds(-61),now.AddSeconds(-20),now.AddSeconds(10),now,60) ||
            AudienceReplayPolicy.WithinWindow(now.AddSeconds(-30),now.AddSeconds(-20),now,now,60))throw new Exception("Replay time bounds.");
        if(!AudienceReplayPolicy.Resource("v0_index.m3u8","Video") || !AudienceReplayPolicy.Resource("a1_seg000001.ts","Audio") ||
            AudienceReplayPolicy.Resource("a0_index.m3u8","Video") || AudienceReplayPolicy.Resource("../master.m3u8","Video") ||
            AudienceReplayPolicy.Resource("master.m3u8","video") || AudienceReplayPolicy.Resource("MASTER.M3U8","Video"))throw new Exception("Replay resource scope.");
        Console.WriteLine("Audience replay policy fixtures passed.");
    }
}
