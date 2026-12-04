using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmPackageAttestation(Guid TenantId,Guid AssetId,string PackageRef,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,bool Encrypted,string SourceSha256,string PackageSha256);

public sealed record DrmLicenseContext(Guid TenantId,Guid AssetId,Guid SessionId,string System,int LifetimeSeconds);

public sealed record DrmManifestGrant(Guid TenantId,Guid AssetId,Guid SessionId,string System,string PackageSha256,
    string Format,string Url,DateTimeOffset ExpiresUtc);

public sealed record DrmPackagingReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,string Status,string? PackageRef);

public sealed record DrmCleanupReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Status);

public interface IDrmLicenseProvider
{
    Task<DrmArtifactInventory> FetchInventoryAsync(DrmPackage package,string packageSha256,CancellationToken ct);
    Task<byte[]> FetchArtifactAsync(DrmPackage package,string packageSha256,string artifactId,string sha256,CancellationToken ct);
    Task<DrmCleanupReceipt> CleanupAsync(DrmPackagingJob job,CancellationToken ct);
    Task<DrmPackagingReceipt> PackageAsync(DrmPackagingJob job,CancellationToken ct);
    Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sourceSha256,CancellationToken ct);
    Task<DrmManifestGrant> ManifestAsync(DrmPackage package,DrmLicenseContext context,CancellationToken ct);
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
    public async Task<DrmArtifactInventory> FetchInventoryAsync(DrmPackage package,string packageSha256,CancellationToken ct)
    {
        if(package.Status is not ("Pending" or "Verified") ||
            packageSha256 is not {Length:64} || !packageSha256.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Invalid package identity.");
        var bytes=await SendAsync(package,"Inventory",new {package.TenantId,package.AssetId,package.ProviderPackageRef,
            packageSha256},"application/json",1048576,ct);
        var inventory=JsonSerializer.Deserialize<DrmArtifactInventory>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing inventory.");
        DrmInventoryValidator.Check(inventory,package.TenantId,package.AssetId,package.ProviderPackageRef,package.Scheme,packageSha256);
        return inventory;
    }
    public async Task<byte[]> FetchArtifactAsync(DrmPackage package,string packageSha256,string artifactId,string sha256,CancellationToken ct)
    {
        if(package.Status is not ("Pending" or "Verified") ||
            packageSha256 is not {Length:64} || !packageSha256.All(char.IsAsciiHexDigit) ||
            sha256 is not {Length:64} || !sha256.All(char.IsAsciiHexDigit) ||
            artifactId is not {Length:>0 and <=120} ||
            !artifactId.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Invalid artifact identity.");
        var bytes=await SendAsync(package,"Artifact",new {package.TenantId,package.AssetId,package.ProviderPackageRef,
            packageSha256,artifactId,sha256},"application/octet-stream",16777216,ct);
        if(!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Security.Cryptography.SHA256.HashData(bytes),Convert.FromHexString(sha256)))
            throw new InvalidDataException("Artifact digest mismatch.");
        return bytes;
    }
    public async Task<DrmCleanupReceipt> CleanupAsync(DrmPackagingJob job,CancellationToken ct)
    {
        if(job.PackageId is not null || job.Status is not ("Cancelled" or "Failed"))
            throw new InvalidDataException("Invalid cleanup job.");
        var bytes=await SendAsync(new DrmPackage{ProviderCode=job.ProviderCode},"Cleanup",new
        {job.TenantId,job.AssetId,jobId=job.Id,job.SourceSha256},"application/json",16384,ct);
        var receipt=JsonSerializer.Deserialize<DrmCleanupReceipt>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing cleanup receipt.");
        if(receipt.TenantId!=job.TenantId || receipt.AssetId!=job.AssetId || receipt.JobId!=job.Id ||
            !string.Equals(receipt.SourceSha256,job.SourceSha256,StringComparison.OrdinalIgnoreCase) ||
            receipt.Status is not ("Pending" or "Cleaned" or "Protected"))
            throw new InvalidDataException("Invalid cleanup receipt.");
        return receipt;
    }
    public async Task<DrmPackagingReceipt> PackageAsync(DrmPackagingJob job,CancellationToken ct)
    {
        var bytes=await SendAsync(new DrmPackage{ProviderCode=job.ProviderCode},"Packaging",new
        {
            job.TenantId,job.AssetId,job.ContentId,jobId=job.Id,job.SourceSha256,job.Scheme,
            job.Widevine,job.PlayReady,job.FairPlay
        },"application/json",16384,ct);
        var receipt=JsonSerializer.Deserialize<DrmPackagingReceipt>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing packaging receipt.");
        if(receipt.TenantId!=job.TenantId || receipt.AssetId!=job.AssetId || receipt.JobId!=job.Id ||
            !string.Equals(receipt.SourceSha256,job.SourceSha256,StringComparison.OrdinalIgnoreCase) || receipt.Scheme!=job.Scheme ||
            receipt.Widevine!=job.Widevine || receipt.PlayReady!=job.PlayReady || receipt.FairPlay!=job.FairPlay ||
            receipt.Status is not ("Processing" or "Completed" or "Failed") ||
            (receipt.Status=="Completed" && (receipt.PackageRef is not {Length:>0 and <=200} ||
                !receipt.PackageRef.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))) ||
            (receipt.Status!="Completed" && receipt.PackageRef is not null))
            throw new InvalidDataException("Invalid packaging receipt.");
        return receipt;
    }
    public async Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sourceSha256,CancellationToken ct)
    {
        var bytes=await SendAsync(package,"Verify",new {package.TenantId,package.AssetId,package.ProviderPackageRef,
            package.Scheme,package.Widevine,package.PlayReady,package.FairPlay,sourceSha256},"application/json",16384,ct);
        return JsonSerializer.Deserialize<DrmPackageAttestation>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing package attestation.");
    }
    public async Task<DrmManifestGrant> ManifestAsync(DrmPackage package,DrmLicenseContext context,CancellationToken ct)
    {
        if(package.Status!="Verified" || package.TenantId!=context.TenantId || package.AssetId!=context.AssetId ||
            context.SessionId==Guid.Empty || context.LifetimeSeconds is <1 or >60 || string.IsNullOrEmpty(package.PackageSha256) ||
            !(context.System switch {"Widevine"=>package.Widevine,"PlayReady"=>package.PlayReady,"FairPlay"=>package.FairPlay,_=>false}))
            throw new InvalidDataException("Invalid DRM manifest context.");
        var deadline=DateTimeOffset.UtcNow.AddSeconds(context.LifetimeSeconds);
        var bytes=await SendAsync(package,"Manifest",new {context.TenantId,context.AssetId,context.SessionId,context.System,
            context.LifetimeSeconds,package.ProviderPackageRef,package.PackageSha256},"application/json",16384,ct);
        var grant=JsonSerializer.Deserialize<DrmManifestGrant>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ??throw new InvalidDataException("Missing manifest grant.");
        var host=config[$"MediaProtection:Drm:Providers:{package.ProviderCode}:ManifestAllowedHost"];
        if(grant.TenantId!=context.TenantId || grant.AssetId!=context.AssetId || grant.SessionId!=context.SessionId ||
            grant.System!=context.System || !string.Equals(grant.PackageSha256,package.PackageSha256,StringComparison.OrdinalIgnoreCase) ||
            grant.Format!=(context.System=="FairPlay"?"hls":"dash") || grant.ExpiresUtc<=DateTimeOffset.UtcNow || grant.ExpiresUtc>deadline ||
            string.IsNullOrWhiteSpace(host) || grant.Url is not {Length:>0 and <=4096} ||
            !Uri.TryCreate(grant.Url,UriKind.Absolute,out var uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) || string.IsNullOrEmpty(uri.Query) ||
            !string.Equals(uri.IdnHost,host,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid manifest grant.");
        return grant;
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
