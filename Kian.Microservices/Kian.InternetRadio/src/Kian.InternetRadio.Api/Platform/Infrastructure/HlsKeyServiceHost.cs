using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Separate private HTTPS process. No application database or media storage dependencies.
public static class HlsKeyServiceHost
{
    private static readonly UTF8Encoding StrictUtf8=new(false,true);
    public sealed record DeriveRequest(string Version,string Algorithm,int Length,string Info);

    public static async Task RunAsync(string[] args)
    {
        var builder=WebApplication.CreateBuilder(args);
        var config=builder.Configuration;
        var source=config["MediaProtection:HlsKeys:Source"];
        if(source is not ("MountedSecret" or "WrappedSecret"))
            throw new InvalidOperationException("Key service requires a protected local master-key source.");
        var credential=config["MediaProtection:HlsKeys:ServiceToken"];
        if(string.IsNullOrWhiteSpace(credential) || credential.Length<43 || credential.Length>256 ||
            !credential.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidOperationException("Key service requires a high-entropy service token.");
        var expected=SHA256.HashData(Encoding.UTF8.GetBytes(credential));
        var port=config.GetValue("MediaProtection:HlsKeys:ServicePort",5443);
        if(port is <1 or >65535) throw new InvalidOperationException("Invalid key service port.");
        var cert=config["MediaProtection:HlsKeys:CertificatePath"];
        if(string.IsNullOrWhiteSpace(cert) || !Path.IsPathFullyQualified(cert))
            throw new InvalidOperationException("HTTPS certificate required.");
        var password=config["MediaProtection:HlsKeys:CertificatePassword"];
        builder.WebHost.ConfigureKestrel(options=>
        {
            options.Limits.MaxRequestBodySize=4096;
            options.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(5);
            options.Limits.MaxConcurrentConnections=128;
            options.ListenAnyIP(port,listen=>
            {
                listen.Protocols=HttpProtocols.Http1AndHttp2;
                listen.UseHttps(cert,password);
            });
        });
        builder.Services.AddSingleton<IHlsMasterKeySource,HlsMasterKeySource>();
        ConfigureRateLimiter(builder,config);
        var app=builder.Build();
        app.UseRateLimiter();
        ConfigureAuthentication(app,expected);
        app.MapPost("/derive",Derive);
        app.MapGet("/health/live",()=>Results.NoContent());
        try { await app.RunAsync(); }
        finally { CryptographicOperations.ZeroMemory(expected); }
    }

    private static void ConfigureRateLimiter(WebApplicationBuilder builder,IConfiguration config)
    {
        builder.Services.AddRateLimiter(options=>
        {
            options.RejectionStatusCode=429;
            options.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(_=>
                RateLimitPartition.GetFixedWindowLimiter("key-service",_=>new FixedWindowRateLimiterOptions
                {
                    PermitLimit=Math.Clamp(config.GetValue("MediaProtection:HlsKeys:RequestsPerSecond",200),1,2000),
                    Window=TimeSpan.FromSeconds(1),QueueLimit=0
                }));
        });
    }

    private static void ConfigureAuthentication(WebApplication app,byte[] expected)
    {
        app.Use(async (http,next)=>
        {
            http.Response.Headers.CacheControl="private, no-store";
            if(!http.Request.IsHttps)
            {
                http.Response.StatusCode=400; return;
            }
            var header=http.Request.Headers.Authorization.ToString();
            if(!header.StartsWith("Bearer ",StringComparison.Ordinal) || header.Length>263)
            {
                http.Response.StatusCode=401; return;
            }
            var actual=SHA256.HashData(Encoding.UTF8.GetBytes(header[7..]));
            var authenticated=CryptographicOperations.FixedTimeEquals(actual,expected);
            CryptographicOperations.ZeroMemory(actual);
            if(!authenticated) { http.Response.StatusCode=401; return; }
            await next();
        });
    }

    private static IResult Derive(DeriveRequest input,IHlsMasterKeySource keys,IConfiguration config)
    {
        if(!HlsSessionEncryption.ValidVersion(input.Version) || !string.Equals(input.Algorithm, "HKDF-SHA256", StringComparison.Ordinal) ||
            input.Length!=16 || string.IsNullOrEmpty(input.Info) || input.Info.Length>2732)
            return Results.BadRequest();
        // Explicit allowlist is separate from the API lifecycle registry.
        var allowed=config.GetSection("MediaProtection:HlsKeys:ServiceAllowedVersions").Get<string[]>() ?? [];
        if(!allowed.Contains(input.Version,StringComparer.Ordinal)) return Results.NotFound();
        byte[] context;
        try
        {
            context=Convert.FromBase64String(input.Info);
            if(context.Length is <1 or >2048 || !ValidContext(input.Version,StrictUtf8.GetString(context)))
                return Results.BadRequest();
        }
        catch(FormatException) { return Results.BadRequest(); }
        catch(DecoderFallbackException) { return Results.BadRequest(); }
        byte[]? master=null;
        try
        {
            master=keys.Read(input.Version);
            if(master.Length!=32) return Results.StatusCode(503);
            var key=HKDF.DeriveKey(HashAlgorithmName.SHA256,master,16,salt:null,info:context);
            return new KeyResponse(key);
        }
        catch(Exception) { return Results.StatusCode(503); }
        finally { if(master is not null) CryptographicOperations.ZeroMemory(master); }
    }

    internal static bool ValidContext(string version,string context)
    {
        if(string.Equals(context, "kian:hls:validation:v1", StringComparison.Ordinal)) return true;
        var p=context.Split(':');
        return p.Length==12 && string.Equals(p[0], "kian", StringComparison.Ordinal) && string.Equals(p[1], "hls", StringComparison.Ordinal) && string.Equals(p[2], "aes128", StringComparison.Ordinal) && string.Equals(p[3], "v1", StringComparison.Ordinal) &&
            string.Equals(p[4], version, StringComparison.Ordinal) && Guid.TryParseExact(p[5],"D",out var tenant) && tenant!=Guid.Empty &&
            long.TryParse(p[6],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var uid) && uid>0 &&
            Guid.TryParseExact(p[7],"D",out var session) && session!=Guid.Empty &&
            Guid.TryParseExact(p[8],"D",out var asset) && asset!=Guid.Empty &&
            Guid.TryParseExact(p[9],"D",out var variant) && variant!=Guid.Empty &&
            System.Text.RegularExpressions.Regex.IsMatch(p[10],@"^(root|[vas][0-9]{1,4})$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)) &&
            int.TryParse(p[11], System.Globalization.CultureInfo.InvariantCulture,out var group) && group is >=0 and <=99999;
    }

    private sealed class KeyResponse(byte[] key) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            try
            {
                httpContext.Response.ContentType="application/octet-stream";
                httpContext.Response.ContentLength=key.Length;
                await httpContext.Response.Body.WriteAsync(key.AsMemory(),httpContext.RequestAborted);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
    }
}
