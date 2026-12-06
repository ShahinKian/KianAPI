#nullable enable
using System.Net;
namespace Kian.Core.Globalization;
public static class TrustedRegion
{
    private static IPAddress Normalize(IPAddress address)=>address.IsIPv4MappedToIPv6?address.MapToIPv4():address;
    public static string? Resolve(IPAddress? peer,IReadOnlyCollection<IPAddress> trustedPeers,IReadOnlyList<string> values)
    {
        if(peer is null || trustedPeers.Count==0 || !trustedPeers.Any(x=>Normalize(x).Equals(Normalize(peer))) || values.Count!=1)return null;
        var value=values[0];
        return value is {Length:2} && value.All(c=>c is >= 'A' and <= 'Z') && value is not ("XX" or "ZZ" or "EU" or "AA" or "T1")?value:null;
    }
    public static bool Allows(IReadOnlyCollection<string> countries,string? resolved)=>
        countries.Count==0 || (resolved is not null && countries.Contains(resolved,StringComparer.Ordinal));
}
