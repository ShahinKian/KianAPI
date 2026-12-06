#nullable enable
using System.Net;
using Kian.Core.Globalization;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Only deploy behind a dedicated edge that strips incoming country headers and overwrites them.
// Do not use shared proxy addresses or trust forwarded client IPs here.
public sealed class TrustedRegionResolver
{
    private readonly IPAddress[] peers;
    private readonly bool enabled;
    public TrustedRegionResolver(IConfiguration config)
    {
        enabled=config.GetValue<bool>("RegionalAccess:TrustedEdge:Enabled");
        var entries=config.GetSection("RegionalAccess:TrustedEdge:Peers").Get<string[]>()??[];
        var parsed=new List<IPAddress>();
        if(entries.Length>32)throw new InvalidOperationException("Too many trusted region peers.");
        foreach(var entry in entries)
        {
            if(!IPAddress.TryParse(entry,out var ip))
                throw new InvalidOperationException("Invalid trusted region peer.");
            if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
            if(IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any)||ip.Equals(IPAddress.IPv6Any))
                throw new InvalidOperationException("Invalid trusted region peer.");
            parsed.Add(ip);
        }
        peers=parsed.ToArray();
        if(enabled && peers.Length==0)throw new InvalidOperationException("Trusted region peer required.");
    }
    public string? Resolve(HttpContext context)
    {
        if(!enabled)return null;
        var values=context.Request.Headers["X-Kian-Edge-Country"].Select(x=>x??"").ToArray();
        var country=TrustedRegion.Resolve(context.Items.TryGetValue(TrustedRegionPeerMiddleware.PeerKey,out var peer)?peer as IPAddress:null,peers,values);
        return Kian.InternetRadio.Api.Platform.RegionalPriceEndpoints.ValidCountry(country)?country:null;
    }
}
public sealed class TrustedRegionMiddleware(RequestDelegate next)
{
    internal const string ItemKey="Kian.TrustedRegion";
    public async Task InvokeAsync(HttpContext context,TrustedRegionResolver resolver)
    {
        context.Items.Remove(ItemKey);
        var country=resolver.Resolve(context);
        if(country is not null)context.Items[ItemKey]=country;
        await next(context);
    }
}

 // Capture the peer before application-level forwarded-header middleware.
 public sealed class TrustedRegionPeerMiddleware(RequestDelegate next)
 {
     internal const string PeerKey="Kian.TrustedRegionPeer";
     public Task InvokeAsync(HttpContext context)
     {
         context.Items[PeerKey]=context.Connection.RemoteIpAddress;
         return next(context);
     }
 }
