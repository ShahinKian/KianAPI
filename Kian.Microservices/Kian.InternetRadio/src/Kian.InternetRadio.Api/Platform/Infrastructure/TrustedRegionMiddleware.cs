#nullable enable
using System.Net;
using Kian.Core.Globalization;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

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
