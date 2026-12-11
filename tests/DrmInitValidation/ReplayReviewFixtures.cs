using Kian.InternetRadio.Api.Platform;
internal static class ReplayReviewFixtures
{
    internal static void Run()
    {
        var n=DateTimeOffset.UtcNow;var start=n.AddSeconds(-30);var retention=n.AddSeconds(20);
        if(!ReplayReviewPolicy.ValidDeadline(n.AddSeconds(10),retention,start,n,60) ||
            ReplayReviewPolicy.ValidDeadline(n.AddSeconds(21),retention,start,n,60) ||
            ReplayReviewPolicy.ValidDeadline(n,retention,start,n,60) ||
            ReplayReviewPolicy.ValidDeadline(n.AddSeconds(31),n.AddSeconds(40),start,n,60) ||
            ReplayReviewPolicy.ValidDeadline(null,retention,start,n,60))throw new Exception("Replay review deadline.");
        Console.WriteLine("Replay rights deadline fixtures passed.");
    }
}
