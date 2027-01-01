#nullable enable
using System.Globalization;
using Kian.Core.Globalization;

namespace Kian.InternetRadio.Api.Tenancy;

internal static class LocalizedProblem
{
    // Preserve legacy response bodies unless the client explicitly opts in.
    internal static IResult Error(string code,IResult legacy)=>new LocalizedResult(code,legacy);
    private sealed class LocalizedResult(string code,IResult legacy):IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            if(!string.Equals(httpContext.Request.Headers["X-Kian-Error-Format"].ToString(), "problem-v1", StringComparison.Ordinal))
            {
                await legacy.ExecuteAsync(httpContext);
                return;
            }
            var culture=httpContext.Items["Kian.ResolvedCulture"] is string resolved
                ?CultureInfo.GetCultureInfo(resolved):CultureInfo.GetCultureInfo("en");
            var message=ApiMessageCatalog.Resolve(code,culture);
            httpContext.Response.Headers.CacheControl="private, no-store";
            httpContext.Response.Headers.ContentLanguage=message.Culture;
            await Results.Problem(statusCode:message.Status,title:message.Message,
                type:"urn:kian:error:"+message.Code,
                extensions:new Dictionary<string,object?>(StringComparer.Ordinal){{"code",message.Code},{"culture",message.Culture}})
                .ExecuteAsync(httpContext);
        }
    }
}
