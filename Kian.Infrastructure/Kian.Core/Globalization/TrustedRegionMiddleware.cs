#nullable enable
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Kian.Core.Globalization;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class TrustedRegionMiddleware(RequestDelegate next)
{
    public const string ItemKey = "Kian.TrustedRegion";

    public static bool PlaybackRegionEnabled(IConfiguration configuration) =>
        configuration.GetValue<bool>("RegionalAccess:HlsEnabled") &&
        configuration.GetValue<bool>("RegionalAccess:TrustedEdge:Enabled") &&
        configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled");

    public static string? PlaybackCountry(HttpContext context, IConfiguration configuration)
    {
        var country = context.Items[ItemKey] as string;
        return PlaybackRegionEnabled(configuration) && TrustedRegion.IsTrustedCountry(country) ? country : null;
    }

    public async Task InvokeAsync(HttpContext context,TrustedRegionResolver resolver)
    {
        context.Items.Remove(ItemKey);
        var country=resolver.Resolve(context);
        if(country is not null)context.Items[ItemKey]=country;
        await next(context);
    }
}
