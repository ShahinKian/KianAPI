using System.Text.Json;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Opt-in server-owned resumable transfer. A SQL session application lock spans the remote operation.
// All contenders use the same tenant/asset lock; no client-signed parts or size-only finalization.
internal static class DurableCaptureMultipart
{
    internal static async Task<IResult> Transfer(Guid tenant,Guid content,Guid asset,string name,string type,long length,Stream source,string digest,
        MediaAssetDbContext db,LibraryDbContext library,MediaStorageRouter router,MediaStorageQuota quota,IConfiguration config,CancellationToken ct,
        bool recoveryOnly=false,Func<CancellationToken,Task<bool>>? stillAllowed=null)
    {
        if(digest.Length!=64 || !digest.All(c=>char.IsAsciiHexDigit(c)) || !source.CanSeek || source.Length!=length ||
            length<=0 || length>ClassroomCaptureImport.StreamingLimit)return Results.BadRequest();
        var key=$"capture-multipart:{tenant:N}:{asset:N}";
        await db.Database.OpenConnectionAsync(ct);
        var acquired=false;
        try
        {
            await using(var cmd=db.Database.GetDbConnection().CreateCommand())
            {
                cmd.CommandText="DECLARE @r int; EXEC @r=sp_getapplock @Resource=@key,@LockMode='Exclusive',@LockOwner='Session',@LockTimeout=0; SELECT @r;";
                var p=cmd.CreateParameter();p.ParameterName="@key";p.Value=key;cmd.Parameters.Add(p);
                acquired=Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture)>=0;
            }
            if(!acquired)return Results.Conflict("Capture transfer already active.");
            return await TransferReservedAsync(tenant,content,asset,name,type,length,source,digest,db,library,router,quota,config,ct,recoveryOnly,stillAllowed);
        }
        finally
        {
            try
            {
                if(acquired)
                {
                    await ReleaseAsync(db,key);
                }
            }
            finally{await db.Database.CloseConnectionAsync();}
        }
    }

    private static async Task<IResult> TransferReservedAsync(Guid tenant,Guid content,Guid asset,string name,string type,long length,Stream source,string digest,MediaAssetDbContext db,LibraryDbContext library,MediaStorageRouter router,MediaStorageQuota quota,IConfiguration config,CancellationToken ct,bool recoveryOnly,Func<CancellationToken,Task<bool>>? stillAllowed)
    {
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.Id==asset,ct);
        var journal=await db.MultipartUploads.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct);
        if(row is null)
        {
            var created=await CreateJournalAsync(db,router,quota,config,tenant,content,asset,name,type,length,digest,recoveryOnly,ct);
            if(created.Error is not null)return created.Error;
            row=created.Asset!;
            journal=created.Journal;
        }
        if(row.TenantId!=tenant || row.ContentId!=content || row.SizeBytes!=length || !string.Equals(row.StorageKey, MultipartMediaStore.Key(tenant,asset), StringComparison.Ordinal) ||
            !string.Equals(row.Status, "Pending", StringComparison.Ordinal) || journal is null || !string.Equals(journal.ServerSourceSha256, digest, StringComparison.Ordinal))return Results.Conflict("Capture journal mismatch.");
        if(journal.ExpiresUtc<=DateTimeOffset.UtcNow)return Results.StatusCode(410);
        if(recoveryOnly && !await TryScheduleRecoveryAsync(db,journal,ct))return Results.Conflict();
        if(stillAllowed is not null && !await stillAllowed(ct))return Results.NotFound();
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage region denied.");
        if(!await UploadAndVerifyAsync(db,router,row,journal,tenant,asset,type,source,length,digest,ct))return Results.Conflict("Stored capture hash mismatch.");
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.ClassroomPrivate && x.Status=="Draft",ct))return Results.Conflict();
        if(stillAllowed is not null && !await stillAllowed(ct))return Results.NotFound();
        await FinalizeAsync(db,row,journal,tenant,asset,content,ct);
        return Results.Ok(new{row.Id,row.Status});
    }

    private static async Task<(MediaAsset? Asset,MediaMultipartUpload? Journal,IResult? Error)> CreateJournalAsync(MediaAssetDbContext db,MediaStorageRouter router,MediaStorageQuota quota,IConfiguration config,Guid tenant,Guid content,Guid asset,string name,string type,long length,string digest,bool recoveryOnly,CancellationToken ct)
    {
        if(recoveryOnly)return (null,null,Results.NotFound());
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await quota.CanReserveAsync(db,tenant,length,limit,ct))return (null,null,Results.Conflict("Storage quota exceeded."));
        var location=await StorageAdmission.SelectAsync(db,router,tenant,length,ct,config.GetValue<bool>("Storage:AutomaticPlacement"));
        if(location is null)return (null,null,Results.Conflict("Storage location unavailable."));
        var row=new MediaAsset{Id=asset,TenantId=tenant,ContentId=content,Name=name,ContentType=type,SizeBytes=length,
            Status="Pending",StorageLocationCode=location,StorageKey=MultipartMediaStore.Key(tenant,asset),CreatedUtc=DateTimeOffset.UtcNow};
        var journal=new MediaMultipartUpload{TenantId=tenant,AssetId=asset,UploadId="",ServerSourceSha256=digest,PartSizeBytes=MultipartMediaStore.ServerPartSize,
            CreatedBy=0,ExpiresUtc=DateTimeOffset.UtcNow.AddDays(1)};
        db.Assets.Add(row);db.MultipartUploads.Add(journal);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return (row,journal,null);
    }

    private static async Task<bool> TryScheduleRecoveryAsync(MediaAssetDbContext db,MediaMultipartUpload journal,CancellationToken ct)
    {
        if(journal.RecoveryAttempts>=8 || journal.NextRecoveryUtc>DateTimeOffset.UtcNow)return false;
        journal.RecoveryAttempts++;
        journal.NextRecoveryUtc=DateTimeOffset.UtcNow.AddMinutes(15);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task FinalizeAsync(MediaAssetDbContext db,MediaAsset row,MediaMultipartUpload journal,Guid tenant,Guid asset,Guid content,CancellationToken ct)
    {
        await using(var tx=await db.Database.BeginTransactionAsync(ct))
        {
            row.Status="Uploaded";
            var now=DateTimeOffset.UtcNow;
            db.Outbox.Add(new MediaOutbox{TenantId=tenant,Type="media.uploaded",CreatedUtc=now,NextAttemptUtc=now,
                Payload=JsonSerializer.Serialize(new{assetId=asset,contentId=content,row.StorageKey})});
            db.MultipartUploads.Remove(journal);
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
    }

    private static async Task ReleaseAsync(MediaAssetDbContext db,string key)
    {
        await using var cmd=db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText="EXEC sp_releaseapplock @Resource=@key,@LockOwner='Session';";
        var p=cmd.CreateParameter();p.ParameterName="@key";p.Value=key;cmd.Parameters.Add(p);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await cmd.ExecuteNonQueryAsync(timeout.Token);
    }

    private static async Task<bool> UploadAndVerifyAsync(MediaAssetDbContext db,MediaStorageRouter router,MediaAsset row,MediaMultipartUpload journal,Guid tenant,Guid asset,string type,Stream source,long length,string digest,CancellationToken ct)
    {
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        var verifier=new S3MediaStore(target.Client,target.Options);
        if(await store.ObjectSizeAsync(tenant,asset,ct) is null)
        {
            if(journal.UploadId.Length==0)
            {
                journal.UploadId=await store.StartAsync(tenant,asset,type,ct);
                await db.SaveChangesAsync(ct);
            }
            await store.ResumeServerAsync(tenant,asset,journal.UploadId,source,length,ct);
        }
        return await verifier.VerifyAsync(tenant,asset,length,digest,ct);
    }
}
