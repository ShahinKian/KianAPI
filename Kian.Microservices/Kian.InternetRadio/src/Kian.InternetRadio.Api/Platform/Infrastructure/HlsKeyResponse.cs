using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsKeyResponse(byte[] key) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        try
        {
            httpContext.Response.Headers.CacheControl="private, no-store";
            httpContext.Response.ContentType="application/octet-stream";
            httpContext.Response.ContentLength=key.Length;
            await httpContext.Response.Body.WriteAsync(key.AsMemory(),httpContext.RequestAborted);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
