using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A narrow remote derivation contract. The master key never enters this process.
public sealed class RemoteHlsKeyDerivation(IHttpClientFactory clients,IConfiguration config)
{
    public bool Enabled=>string.Equals(config["MediaProtection:HlsKeys:Source"],"RemoteDerivation",StringComparison.Ordinal);

    public async Task<byte[]> DeriveAsync(string version,byte[] context,CancellationToken ct)
    {
        if(!HlsSessionEncryption.ValidVersion(version) || context.Length is <1 or >2048)
            throw new InvalidDataException("Invalid remote key context.");
        var endpoint=config["MediaProtection:HlsKeys:RemoteEndpoint"];
        if(!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri) || !string.Equals(uri.Scheme, "https", StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("HTTPS key service endpoint required.");
        var allowed=config["MediaProtection:HlsKeys:RemoteAllowedHost"];
        if(string.IsNullOrWhiteSpace(allowed) || !string.Equals(uri.IdnHost,allowed,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Key service host not allowed.");
        var token=config["MediaProtection:HlsKeys:RemoteToken"];
        if(string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Key service credential missing.");
        using var request=new HttpRequestMessage(HttpMethod.Post,uri);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        request.Content=JsonContent.Create(new {version,algorithm="HKDF-SHA256",length=16,info=Convert.ToBase64String(context)});
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var client=clients.CreateClient("hls-key-service");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if(!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is >16 ||
            !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/octet-stream", StringComparison.Ordinal))
            throw new InvalidOperationException("Remote key service rejected request.");
        await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
        var key=new byte[16];
        try
        {
            await stream.ReadExactlyAsync(key,timeout.Token);
            var extra=new byte[1];
            if(await stream.ReadAsync(extra.AsMemory(),timeout.Token)!=0)
            {
                CryptographicOperations.ZeroMemory(extra);
                throw new InvalidDataException("Unexpected remote key length.");
            }
            return key;
        }
        catch { CryptographicOperations.ZeroMemory(key); throw; }
    }

    public async Task ValidateAsync(string version,CancellationToken ct)
    {
        var key=await DeriveAsync(version,System.Text.Encoding.UTF8.GetBytes("kian:hls:validation:v1"),ct);
        CryptographicOperations.ZeroMemory(key);
    }
}
