using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsKeyResponse(byte[] key) : IResult
{
    public async Task ExecuteAsync(HttpContext context)
    {
        try
        {
            context.Response.Headers.CacheControl="private, no-store";
            context.Response.ContentType="application/octet-stream";
            context.Response.ContentLength=key.Length;
            await context.Response.Body.WriteAsync(key.AsMemory(),context.RequestAborted);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
