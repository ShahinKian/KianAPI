using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsReplicaWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,ILogger<HlsReplicaWorker> logger) : BackgroundService
{
    private static readonly TimeSpan JobLimit=TimeSpan.FromHours(4);
    private static readonly TimeSpan LeaseLimit=TimeSpan.FromHours(5);
    private const int MaxObjects=250000;
    private const int MaxObjectBytes=64*1024*1024;
    public static string Prefix(MediaVariantReplica row)=>$"tenants/{row.TenantId:D}/variant-replicas/{row.VariantId:D}/{row.Id:D}/";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await SweepAsync(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("HLS replica sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.VariantReplicas.Where(x=>x.Status=="Copying" && x.LeaseUntilUtc<=now && x.Attempts>=3)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Failed").SetProperty(x=>x.Error,"AttemptsExhausted")
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        var eligible=db.VariantReplicas.Where(x=>x.Attempts<3 && !db.ReplicaDisposals.Any(d=>d.TenantId==x.TenantId && d.Kind=="HLS" && d.ReplicaId==x.Id && d.Status=="Held") && (x.Status=="Queued" ||
            (x.Status=="Copying" && x.LeaseUntilUtc<=now)));
        var id=await eligible.OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await eligible.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Copying")
            .SetProperty(x=>x.LeaseId,(Guid?)lease).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.Add(LeaseLimit))
            .SetProperty(x=>x.Attempts,x=>x.Attempts+1),ct)!=1) return;
        var row=await db.VariantReplicas.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(JobLimit);
        try
        {
            var count=await CopyAsync(db,row,deadline.Token);
            var finished=DateTimeOffset.UtcNow;
            await db.VariantReplicas.Where(x=>x.Id==row.Id && x.Status=="Copying" && x.LeaseId==lease && x.LeaseUntilUtc>finished)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Verified").SetProperty(x=>x.ObjectCount,count)
                    .SetProperty(x=>x.VerifiedUtc,(DateTimeOffset?)finished).SetProperty(x=>x.Error,(string?)null)
                    .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await db.VariantReplicas.Where(x=>x.Id==row.Id && x.Status=="Copying" && x.LeaseId==lease)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.Attempts>=3?"Failed":"Queued")
                    .SetProperty(x=>x.Error,ex.GetType().Name).SetProperty(x=>x.LeaseId,(Guid?)null)
                    .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("HLS replica failed: {ReplicaId} {ErrorType}",row.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }

    private async Task<int> CopyAsync(MediaAssetDbContext db,MediaVariantReplica row,CancellationToken ct)
    {
        var variant=await db.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
            x.AssetId==row.AssetId && x.Id==row.VariantId && x.Format=="HLS",ct);
        var prefix=$"tenants/{row.TenantId:D}/assets/{row.AssetId:D}/hls/{row.VariantId:D}/";
        if(variant is null || !string.Equals(variant.ObjectPrefix, prefix, StringComparison.Ordinal) || (!string.Equals(row.Purpose, "Restore", StringComparison.Ordinal) && !string.Equals(variant.StorageLocationCode, row.SourceCode, StringComparison.Ordinal)) ||
            variant.SizeBytes!=row.SizeBytes || string.Equals(row.SourceCode, row.DestinationCode, StringComparison.Ordinal) ||
            variant.ManifestName is not ("master.m3u8" or "index.m3u8"))
            throw new InvalidDataException("Variant changed.");
        prefix=await ResolveSourcePrefixAsync(db,row,prefix,ct);
        if(!await StorageRegionPolicy.AllowsAsync(db,row.TenantId,row.SourceCode,ct) || !await StorageRegionPolicy.AllowsAsync(db,row.TenantId,row.DestinationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var source=router.Resolve(row.SourceCode);
        var target=router.Resolve(row.DestinationCode);
        var objects=await InventoryAsync(source,prefix,row.SizeBytes,ct);
        if(!objects.ContainsKey(variant.ManifestName)) throw new InvalidDataException("Manifest missing.");
        // Validate the reachable playlist graph; every listed object must be referenced.
        var reachable=new HashSet<string>(StringComparer.Ordinal);
        await VisitAsync(variant.ManifestName,objects,reachable,source,prefix,ct);
        if(reachable.Count!=objects.Count) throw new InvalidDataException("Unexpected HLS objects.");
        foreach(var item in objects.OrderBy(x=>x.Key.EndsWith(".m3u8",StringComparison.Ordinal)))
        {
            ct.ThrowIfCancellationRequested();
            if(!await db.VariantReplicas.AnyAsync(x=>x.Id==row.Id && x.LeaseId==row.LeaseId &&
                x.LeaseUntilUtc>DateTimeOffset.UtcNow && x.Status=="Copying",ct)) throw new InvalidOperationException("Lease lost.");
            var bytes=await ReadAsync(source,prefix+item.Key,item.Value,ct);
            var hash=SHA256.HashData(bytes);
            var destinationKey=Prefix(row)+item.Key;
            if(await MatchesAsync(target,destinationKey,item.Value,hash,ct)) continue;
            using var stream=new MemoryStream(bytes,writable:false);
            var contentType=item.Key.EndsWith(".vtt",StringComparison.Ordinal)?"text/vtt":"video/mp2t";
            if(item.Key.EndsWith(".m3u8",StringComparison.Ordinal))contentType="application/vnd.apple.mpegurl";
            await target.Client.PutObjectAsync(new PutObjectRequest { BucketName=target.Options.Bucket,Key=destinationKey,
                InputStream=stream,ContentType=contentType },ct);
            if(!await MatchesAsync(target,destinationKey,item.Value,hash,ct)) throw new InvalidDataException("Replica hash mismatch.");
        }
        return objects.Count;
    }

    private static async Task<Dictionary<string,long>> InventoryAsync(MediaStorageTarget source,string prefix,long expected,CancellationToken ct)
    {
        var objects=new Dictionary<string,long>(StringComparer.Ordinal);
        var request=new ListObjectsV2Request { BucketName=source.Options.Bucket,Prefix=prefix,MaxKeys=1000 };
        long total=0;
        while(true)
        {
            var page=await source.Client.ListObjectsV2Async(request,ct);
            foreach(var item in page.S3Objects??[])
            {
                if(!item.Key.StartsWith(prefix,StringComparison.Ordinal)) throw new InvalidDataException("Invalid object prefix.");
                var relative=item.Key[prefix.Length..];
                var size=item.Size.GetValueOrDefault();
                if(size<=0 || size>MaxObjectBytes || !Regex.IsMatch(relative,@"^(master\.m3u8|((v[0-9]{1,4}|[as][0-7])/)?(index\.m3u8|seg[0-9]{6}\.(ts|vtt)))$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)) ||
                    !objects.TryAdd(relative,size)) throw new InvalidDataException("Invalid HLS object.");
                total=checked(total+size);
                if(total>expected || objects.Count>MaxObjects) throw new InvalidDataException("Replica budget exceeded.");
            }
            if(page.IsTruncated!=true) break;
            if(string.IsNullOrEmpty(page.NextContinuationToken) || string.Equals(page.NextContinuationToken, request.ContinuationToken, StringComparison.Ordinal))
                throw new InvalidDataException("Invalid pagination.");
            request.ContinuationToken=page.NextContinuationToken;
        }
        if(total!=expected) throw new InvalidDataException("HLS size mismatch.");
        return objects;
    }
    private static async Task<byte[]> ReadAsync(MediaStorageTarget target,string key,long size,CancellationToken ct)
    {
        using var response=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
        if(response.ContentLength!=size || size<=0 || size>MaxObjectBytes) throw new InvalidDataException("Object size mismatch.");
        var bytes=new byte[checked((int)size)];
        await response.ResponseStream.ReadExactlyAsync(bytes,ct);
        if(await response.ResponseStream.ReadAsync(new byte[1].AsMemory(),ct)!=0) throw new InvalidDataException("Unexpected extra bytes.");
        return bytes;
    }
    private static async Task<bool> MatchesAsync(MediaStorageTarget target,string key,long size,byte[] hash,CancellationToken ct)
    {
        try
        {
            using var response=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
            return response.ContentLength==size && CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(response.ResponseStream,ct),hash);
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { return false; }
    }

    private async Task<string> ResolveSourcePrefixAsync(MediaAssetDbContext db,MediaVariantReplica row,string prefix,CancellationToken ct)
    {
        if(string.Equals(row.Purpose, "Restore", StringComparison.Ordinal))
        {
            var archive=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
                x.Id==row.ArchiveSourceReplicaId && x.AssetId==row.AssetId && x.VariantId==row.VariantId &&
                x.Purpose=="Archive" && x.Status=="Verified" && x.DestinationCode==row.SourceCode && x.SizeBytes==row.SizeBytes,ct);
            if(archive is null || await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==row.TenantId &&
                x.Kind=="HLS" && x.ReplicaId==archive.Id && x.Status=="Held",ct)) throw new InvalidDataException("Archive unavailable.");
            if(config.GetValue<bool>($"Storage:Locations:{archive.DestinationCode}:ColdRestoreEnabled") &&
                (!config.GetValue<bool>("MediaMaintenance:HlsColdRestoreEnabled") ||
                !await db.HlsColdRestores.AnyAsync(x=>x.TenantId==row.TenantId && x.ReplicaId==archive.Id &&
                    x.VariantId==row.VariantId && x.Status=="Available" && x.ReadyObjects==x.ObjectCount &&
                    x.AvailableUntilUtc>DateTimeOffset.UtcNow.AddHours(4),ct)))
                throw new InvalidDataException("Cold archive restore window insufficient.");
            prefix=Prefix(archive);
        }
        return prefix;
    }

    private static async Task VisitAsync(string name,Dictionary<string,long> objects,HashSet<string> reachable,MediaStorageTarget source,string prefix,CancellationToken ct)
    {
        if(!objects.TryGetValue(name,out var size)) throw new InvalidDataException("Missing referenced object.");
        if(!reachable.Add(name)) return;
        if(!name.EndsWith(".m3u8",StringComparison.Ordinal)) return;
        if(size>1024*1024) throw new InvalidDataException("Manifest too large.");
        var bytes=await ReadAsync(source,prefix+name,size,ct);
        var lines=System.Text.Encoding.UTF8.GetString(bytes).Replace("\r","",StringComparison.Ordinal).Split('\n');
        if(lines.Length==0 || !string.Equals(lines[0], "#EXTM3U", StringComparison.Ordinal)) throw new InvalidDataException("Invalid playlist.");
        var master=string.Equals(name, "master.m3u8", StringComparison.Ordinal);
        if(!master && !lines.Contains("#EXT-X-ENDLIST")) throw new InvalidDataException("Incomplete media playlist.");
        var folder=name.Contains('/')?name[..(name.LastIndexOf('/')+1)]:"";
        var references=0;
        foreach(var line in lines)
        {
            if(string.IsNullOrWhiteSpace(line)) continue;
            string child;
            if(line.Contains("URI=",StringComparison.OrdinalIgnoreCase))
            {
                var match=Regex.Match(line,",URI=\"(?<resource>[as][0-7]/index\\.m3u8)\"$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
                if(!master || !line.StartsWith("#EXT-X-MEDIA:",StringComparison.Ordinal) || !match.Success ||
                    line.IndexOf("URI=",StringComparison.OrdinalIgnoreCase)!=match.Index+1)
                    throw new InvalidDataException("Invalid playlist URI.");
                child=match.Groups["resource"].Value;
            }
            else if(line.StartsWith('#')) continue;
            else child=line;
            if(master ? !Regex.IsMatch(child,@"^(v[0-9]{1,4}|[as][0-7])/index\.m3u8$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)) :
                !Regex.IsMatch(child,@"^seg[0-9]{6}\.(ts|vtt)$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1))) throw new InvalidDataException("Invalid playlist reference.");
            references++;
            await VisitAsync(folder+child,objects,reachable,source,prefix,ct);
        }
        if(references==0) throw new InvalidDataException("Empty playlist.");
    }
}
