#nullable enable
using System.Net;
using Kian.Core.Globalization;
internal static class RegionFixtures
{
    public static void Run()
    {
        static void Check(bool ok){if(!ok)throw new InvalidOperationException("Trusted region fixture failed.");}
        var edge=IPAddress.Parse("192.0.2.10"); var other=IPAddress.Parse("192.0.2.11");
        Check(TrustedRegion.Resolve(edge,[edge],["DE"])=="DE");
        Check(TrustedRegion.Resolve(other,[edge],["DE"]) is null);
        Check(TrustedRegion.Resolve(null,[edge],["DE"]) is null);
        Check(TrustedRegion.Resolve(edge,[],["DE"]) is null);
        Check(TrustedRegion.Resolve(edge,[edge],["DE","US"]) is null);
        Check(TrustedRegion.Resolve(edge,[edge],["DE,US"]) is null);
        Check(TrustedRegion.Resolve(edge,[edge],["de"]) is null);
        Check(TrustedRegion.Resolve(edge,[edge],["ZZ"]) is null);
        Check(TrustedRegion.Resolve(edge.MapToIPv6(),[edge],["DE"])=="DE");
        Check(TrustedRegion.Allows([],null));
        Check(!TrustedRegion.Allows(["DE"],null));
        Check(!TrustedRegion.Allows(["DE"],"US"));
        Check(TrustedRegion.Allows(["DE"],"DE"));
        Console.WriteLine("Trusted region fixtures passed.");
    }
}
