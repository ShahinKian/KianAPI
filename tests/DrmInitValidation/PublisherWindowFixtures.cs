using Kian.InternetRadio.Api.Platform;
internal static class PublisherWindowFixtures
{
    internal static void Run()
    {
        if(!PublisherWindowPolicy.Valid(30,false,false) || PublisherWindowPolicy.Valid(31,true,false) ||
            PublisherWindowPolicy.Valid(31,false,true) || !PublisherWindowPolicy.Valid(3600,true,true) ||
            PublisherWindowPolicy.Valid(3601,true,true) || PublisherWindowPolicy.Valid(29,true,true))
            throw new Exception("Publisher window policy.");
        var n=DateTimeOffset.UtcNow;
        if(PublisherWindowPolicy.Deadline(n,n.AddSeconds(50),3600)!=n.AddSeconds(50) ||
            PublisherWindowPolicy.Deadline(n,n.AddHours(2),3600)!=n.AddHours(1))
            throw new Exception("Publisher deadline clipping.");
        Console.WriteLine("Supervised publisher window fixtures passed.");
    }
}
