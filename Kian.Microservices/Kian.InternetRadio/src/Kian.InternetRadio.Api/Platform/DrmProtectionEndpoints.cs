using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class DrmProtectionEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/drm").RequireAuthorization().RequireRateLimiting("tenant-api");
        if (PlatformModules.HasDrmPackagingDependencies(app.Configuration))
            DrmPackagingEndpoints.Map(g);
        DrmVerificationEndpoints.Map(g);
        g.MapGet("/policy",Read);
        g.MapPut("/policy",Save).RequireAuthorization("PlatformAdmin");
        g.MapGet("/packages",List);
        g.MapPost("/packages",Register).RequireAuthorization("PlatformAdmin");
        g.MapPost("/packages/{package:guid}/verify",Verify).RequireAuthorization("PlatformAdmin");
        g.MapPost("/packages/{package:guid}/recheck",Recheck).RequireAuthorization("PlatformAdmin");
        g.MapPost("/packages/{package:guid}/revoke",Revoke).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static async Task<IResult> Read(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmProtectionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        return row is null?Results.Ok(new {required=false,widevine=false,playReady=false,fairPlay=false}):Results.Ok(row);
    }
    public sealed record PolicyRequest(bool Required,bool Widevine,bool PlayReady,bool FairPlay,bool ConfirmBlockingPlayback,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,PolicyRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user);
        if(actor<=0 || (input.Required && (!(input.Widevine || input.PlayReady || input.FairPlay) || !input.ConfirmBlockingPlayback)))
            return Results.BadRequest("Mandatory DRM blocks legacy playback until license and package delivery are available.");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.DrmProtectionPolicies.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null?input.RowVersion is not null:input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(row is null) { row=new DrmProtectionPolicy{TenantId=tenant}; db.DrmProtectionPolicies.Add(row); }
        var now=DateTimeOffset.UtcNow;
        row.Required=input.Required; row.Widevine=input.Widevine; row.PlayReady=input.PlayReady; row.FairPlay=input.FairPlay;
        row.Revision=Guid.NewGuid(); row.UpdatedUtc=now; row.UpdatedBy=actor;
        db.DrmPolicyAudits.Add(new DrmPolicyAudit{TenantId=tenant,Revision=row.Revision,ActorId=actor,Required=row.Required,CreatedUtc=now});
        await db.PlaybackSessions.Where(x=>x.TenantId==tenant && x.EndedUtc==null && (row.Required || x.DrmPackageId!=null))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now),ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    private static async Task<IResult> List(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.DrmPackages.AsNoTracking().Where(x=>x.TenantId==tenant).OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record PackageRequest(Guid AssetId,string ProviderCode,string ProviderPackageRef,string Scheme,bool Widevine,bool PlayReady,bool FairPlay);
    private static async Task<IResult> Register(Guid tenant,PackageRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user);
        if(actor<=0 || !DrmProtection.ValidCode(input.ProviderCode) || input.ProviderPackageRef is not {Length:>0 and <=200} ||
            !input.ProviderPackageRef.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ||
            input.Scheme is not ("cenc" or "cbcs") || !(input.Widevine || input.PlayReady || input.FairPlay) ||
            (input.FairPlay && !string.Equals(input.Scheme, "cbcs", StringComparison.Ordinal))) return Results.BadRequest();
        var media=http.RequestServices.GetService<MediaAssetDbContext>();
        if(media is null) return Results.StatusCode(503);
        var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.AssetId && x.Status=="Ready" &&
            (x.ContentType.StartsWith("video/") || x.ContentType.StartsWith("audio/")),ct);
        if(asset is null || !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(await db.DrmPackages.AnyAsync(x=>x.TenantId==tenant && x.ProviderCode==input.ProviderCode && x.ProviderPackageRef==input.ProviderPackageRef,ct))
            return Results.Conflict();
        var row=new DrmPackage{TenantId=tenant,ContentId=asset.ContentId,AssetId=asset.Id,ProviderCode=input.ProviderCode,
            ProviderPackageRef=input.ProviderPackageRef,Scheme=input.Scheme,Widevine=input.Widevine,PlayReady=input.PlayReady,
            FairPlay=input.FairPlay,CreatedBy=actor,CreatedUtc=DateTimeOffset.UtcNow};
        db.DrmPackages.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Created($"/api/v1/tenants/{tenant:D}/drm/packages/{row.Id:D}",row);
    }
    private static bool ValidHash(string? hash)=>hash is {Length:64} && hash.All(char.IsAsciiHexDigit);
    private static async Task<IResult> Verify(Guid tenant,Guid package,RevokeRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IDrmLicenseProvider provider,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user);
        if(actor<=0) return Results.Unauthorized();
        var row=await db.DrmPackages.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==package,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Pending", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var media=http.RequestServices.GetService<MediaAssetDbContext>();
        if(media is null) return Results.StatusCode(503);
        var source=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==row.AssetId &&
            x.ContentId==row.ContentId && x.Status=="Ready",ct);
        if(source is null || !ValidHash(source.Sha256)) return Results.Conflict("Verified source digest required.");
        DrmPackageAttestation attestation;
        try { attestation=await provider.VerifyAsync(row,source.Sha256!,ct); }
        catch(Exception) when(!ct.IsCancellationRequested) { return Results.StatusCode(502); }
        if(!attestation.Encrypted || attestation.TenantId!=tenant || attestation.AssetId!=row.AssetId ||
            !string.Equals(attestation.PackageRef, row.ProviderPackageRef, StringComparison.Ordinal) || !string.Equals(attestation.Scheme, row.Scheme, StringComparison.Ordinal) ||
            attestation.Widevine!=row.Widevine || attestation.PlayReady!=row.PlayReady || attestation.FairPlay!=row.FairPlay ||
            !string.Equals(attestation.SourceSha256,source.Sha256,StringComparison.OrdinalIgnoreCase) || !ValidHash(attestation.PackageSha256))
            return Results.Conflict("Provider attestation mismatch.");
        var (evidence,error)=await VerifyStructureAsync(http,row,attestation.PackageSha256,ct);
        if(error is not null)return error;
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!await media.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId && x.ContentId==row.ContentId &&
            x.Status=="Ready" && x.Sha256==source.Sha256,ct)) return Results.Conflict("Source changed.");
        row.SourceSha256=source.Sha256!.ToUpperInvariant(); row.PackageSha256=attestation.PackageSha256.ToUpperInvariant();
        row.VerifiedUtc=DateTimeOffset.UtcNow; row.VerifiedBy=actor; row.Status="Verified";
        if(evidence is not null) DrmStructuralEvidence.Record(row,row.PackageSha256,actor,evidence);
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
    public sealed record RevokeRequest(byte[] RowVersion);
    private static async Task<IResult> Revoke(Guid tenant,Guid package,RevokeRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackages.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==package,ct);
        if(row is null) return Results.NotFound();
        if(string.Equals(row.Status, "Revoked", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        row.Status="Revoked";
        await db.PlaybackSessions.Where(x=>x.TenantId==tenant && x.DrmPackageId==package && x.EndedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }

    private static async Task<IResult> Recheck(Guid tenant,Guid package,RevokeRequest input,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,DrmStructuralVerifier verifier,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackages.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==package,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Verified", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion) ||
            !ValidHash(row.PackageSha256) || !ValidHash(row.SourceSha256)) return Results.Conflict();
        var media=http.RequestServices.GetService<MediaAssetDbContext>();
        if(media is null) return Results.StatusCode(503);
        async Task<bool> Current()=>await media.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId &&
            x.ContentId==row.ContentId && x.Status=="Ready" && x.Sha256==row.SourceSha256,ct);
        if(!await Current()) return Results.Conflict();
        DrmStructuralVerifier.Evidence evidence;
        try { evidence=await verifier.VerifyAsync(row,row.PackageSha256!,ct); }
        catch(DrmVerificationBusyException) { return Results.StatusCode(429); }
        catch(InvalidDataException) { return Results.Conflict("Structural verification failed."); }
        catch(System.Xml.XmlException) { return Results.Conflict("Structural verification failed."); }
        catch(Exception) when(!ct.IsCancellationRequested) { return Results.StatusCode(502); }
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!await Current()) return Results.Conflict();
        DrmStructuralEvidence.Record(row,row.PackageSha256!,actor,evidence);
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }

    private static async Task<(DrmStructuralVerifier.Evidence? Evidence,IResult? Error)> VerifyStructureAsync(HttpContext http,DrmPackage row,string digest,CancellationToken ct)
    {
        DrmStructuralVerifier.Evidence? evidence=null;
        if(DrmStructuralEvidence.Required(http.RequestServices.GetRequiredService<IConfiguration>()))
        {
            try
            {
                evidence=await http.RequestServices.GetRequiredService<DrmStructuralVerifier>().VerifyAsync(row,digest,ct);
            }
            catch(DrmVerificationBusyException) { return (null,Results.StatusCode(429)); }
            catch(InvalidDataException) { return (null,Results.Conflict("Structural verification failed.")); }
            catch(System.Xml.XmlException) { return (null,Results.Conflict("Structural verification failed.")); }
            catch(Exception) when(!ct.IsCancellationRequested) { return (null,Results.StatusCode(502)); }
        }
        return (evidence,null);
    }
}
