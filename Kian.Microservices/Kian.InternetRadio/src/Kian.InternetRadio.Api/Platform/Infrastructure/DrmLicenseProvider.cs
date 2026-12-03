using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmPackageAttestation(Guid TenantId,Guid AssetId,string PackageRef,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,bool Encrypted,string SourceSha256,string PackageSha256);

public sealed record DrmLicenseContext(Guid TenantId,Guid AssetId,Guid SessionId,string System,int LifetimeSeconds);

public interface IDrmLicenseProvider
{
    Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sourceSha256,CancellationToken ct);
    Task<byte[]> IssueAsync(DrmPackage package,DrmLicenseContext context,byte[] challenge,CancellationToken ct);
}

// Contract for a trusted private DRM integration bridge, not a native CDM or vendor license server.
public sealed class HttpDrmLicenseProvider(IHttpClientFactory clients,IConfiguration config) : IDrmLicenseProvider
{
    private async Task<byte[]> SendAsync(DrmPackage package,string operation,object payload,string mediaType,int limit,CancellationToken ct)
    {
        if(!DrmProtection.ValidCode(package.ProviderCode)) throw new InvalidDataException("Invalid provider code.");
        var section=config.GetSection($"MediaProtection:Drm:Providers:{package.ProviderCode}");
        if(!section.GetValue<bool>("Enabled")) throw new InvalidOperationException("DRM provider disabled.");
        if(!Uri.TryCreate(section[operation+"Endpoint"],UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !string.Equals(uri.IdnHost,section["AllowedHost"],StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid DRM provider endpoint.");
        var token=section["Token"];
        if(string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("DRM provider credential missing.");
        using var request=new HttpRequestMessage(HttpMethod.Post,uri);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        request.Content=JsonContent.Create(payload);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var client=clients.CreateClient("drm-provider");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if(!response.IsSuccessStatusCode || response.Content.Headers.ContentLength>limit ||
            response.Content.Headers.ContentType?.MediaType!=mediaType) throw new InvalidDataException("DRM provider response rejected.");
        await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer=new MemoryStream();
        var chunk=new byte[8192];
        int n;
        while((n=await stream.ReadAsync(chunk.AsMemory(),timeout.Token))!=0)
        {
            if(buffer.Length+n>limit) throw new InvalidDataException("DRM provider response too large.");
            await buffer.WriteAsync(chunk.AsMemory(0,n),timeout.Token);
        }
        if(buffer.Length==0) throw new InvalidDataException("Empty DRM provider response.");
        return buffer.ToArray();
    }
    public async Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sourceSha256,CancellationToken ct)
    {
        var bytes=await SendAsync(package,"Verify",new {package.TenantId,package.AssetId,package.ProviderPackageRef,
            package.Scheme,package.Widevine,package.PlayReady,package.FairPlay,sourceSha256},"application/json",16384,ct);
        return JsonSerializer.Deserialize<DrmPackageAttestation>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing package attestation.");
    }
    public Task<byte[]> IssueAsync(DrmPackage package,DrmLicenseContext context,byte[] challenge,CancellationToken ct)
    {
        if(package.Status!="Verified" || package.TenantId!=context.TenantId || package.AssetId!=context.AssetId ||
            context.SessionId==Guid.Empty || context.LifetimeSeconds is <1 or >120 ||
            challenge.Length is <1 or >65536 ||
            !(context.System switch {"Widevine"=>package.Widevine,"PlayReady"=>package.PlayReady,"FairPlay"=>package.FairPlay,_=>false}))
            throw new InvalidDataException("Invalid DRM license context.");
        return SendAsync(package,"License",new {context.TenantId,context.AssetId,context.SessionId,context.System,
            context.LifetimeSeconds,package.ProviderPackageRef,package.PackageSha256,challenge=Convert.ToBase64String(challenge)},
            "application/octet-stream",262144,ct);
    }
}
