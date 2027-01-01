#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kian.InternetRadio.Api.Platform;

// Internal control-plane foundation. A reservation is not proof of running media.
internal sealed class LiveTranscodingAdmission(StreamingDbContext db)
{
    internal async Task<Guid?> ClaimAsync(Guid tenant,Guid channel,Guid publisher,Guid worker,int units,int globalLimit,int tenantLimit,CancellationToken ct,int windowSeconds=10)
    {
        if(tenant==Guid.Empty || channel==Guid.Empty || publisher==Guid.Empty || worker==Guid.Empty ||
            windowSeconds is not (10 or 25) || units is <1 or >64 || globalLimit is <1 or >4096 || tenantLimit<1 || tenantLimit>globalLimit)return null;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        if(!await LockAsync(ct))return null;
        var now=DateTimeOffset.UtcNow;
        var ready=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now)
            .SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==publisher,ct);
        if(ready is null)return null;
        var expires=now.AddSeconds(windowSeconds);
        if(expires>ready.ExpiresUtc)expires=ready.ExpiresUtc;
        if(expires<=now)return null;
        var open=db.LiveTranscodingLeases.Where(x=>x.EndedUtc==null);
        await open.Where(x=>x.ExpiresUtc<=now).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now).SetProperty(x=>x.EndReason,"Expired"),ct);
        if(await open.AnyAsync(x=>x.PublisherLeaseId==publisher,ct))return null;
        var total=await open.SumAsync(x=>(int?)x.Units,ct)??0;
        var local=await open.Where(x=>x.TenantId==tenant).SumAsync(x=>(int?)x.Units,ct)??0;
        if(units>globalLimit-total || units>tenantLimit-local)return null;
        var row=new LiveTranscodingLease{TenantId=tenant,ChannelId=channel,PublisherLeaseId=publisher,WorkerId=worker,
            Units=units,StartedUtc=now,ExpiresUtc=expires,HeartbeatUtc=now};
        db.LiveTranscodingLeases.Add(row);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return row.Id;
    }

    private async Task<bool> LockAsync(CancellationToken ct)
    {
        // All workers sharing this database serialize global admission using a fixed resource.
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=(db.Database.CurrentTransaction??throw new InvalidOperationException("Encoder transaction required.")).GetDbTransaction();
        command.CommandText="DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'kian:live-transcoding:global',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @r;";
        command.CommandTimeout=5;
        return await command.ExecuteScalarAsync(ct) is int code && code>=0;
    }

    // Renew only an existing live claim; no resurrection and no extension beyond publisher expiry.
    internal async Task<DateTimeOffset?> RenewAsync(Guid tenant,Guid channel,Guid publisher,Guid lease,Guid worker,Guid source,CancellationToken ct,int windowSeconds=10)
    {
        if(windowSeconds is not (10 or 25))return null;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        if(!await LockAsync(ct))return null;
        var now=DateTimeOffset.UtcNow;
        var ready=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now)
            .SingleOrDefaultAsync(x=>x.Id==publisher && x.ChannelId==channel && x.SourceId==source,ct);
        if(ready is null)return null;
        var expires=now.AddSeconds(windowSeconds);
        if(expires>ready.ExpiresUtc)expires=ready.ExpiresUtc;
        if(expires<=now)return null;
        var changed=await db.LiveTranscodingLeases.Where(x=>x.Id==lease && x.TenantId==tenant &&
            x.ChannelId==channel && x.PublisherLeaseId==publisher && x.WorkerId==worker && x.EndedUtc==null && x.ExpiresUtc>now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ExpiresUtc,expires).SetProperty(x=>x.HeartbeatUtc,now),ct);
        if(changed!=1)return null;
        await tx.CommitAsync(ct);return expires;
    }

    internal async Task<DateTimeOffset?> RelayDeadlineAsync(Guid tenant,Guid channel,Guid source,Guid lease,Guid worker,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var ready=LiveRuntimeEndpoints.ReadyLeases(db,tenant,now);
        return await db.LiveTranscodingLeases.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.Id==lease && x.WorkerId==worker && x.EndedUtc==null && x.ExpiresUtc>now &&
            ready.Any(p=>p.Id==x.PublisherLeaseId && p.ChannelId==channel && p.SourceId==source))
            .Select(x=>(DateTimeOffset?)x.ExpiresUtc).SingleOrDefaultAsync(ct);
    }

    internal async Task<bool> IsCurrentAsync(Guid tenant,Guid channel,Guid publisher,Guid lease,Guid worker,CancellationToken ct,Guid? source=null)
    {
        var now=DateTimeOffset.UtcNow;
        return await db.LiveTranscodingLeases.AsNoTracking().AnyAsync(x=>x.Id==lease && x.TenantId==tenant &&
            x.ChannelId==channel && x.PublisherLeaseId==publisher && x.WorkerId==worker && x.EndedUtc==null && x.ExpiresUtc>now,ct)
            && await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).AnyAsync(x=>x.Id==publisher && x.ChannelId==channel && (source==null || x.SourceId==source),ct);
    }

    internal async Task<bool> ReleaseAsync(Guid tenant,Guid lease,Guid worker,CancellationToken ct,string reason="Released")
    {
        if(reason is not ("Released" or "Completed" or "Failed" or "Cancelled" or "LeaseLost"))
            throw new ArgumentException("Invalid encoder termination reason.", nameof(reason));
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        if(!await LockAsync(ct))return false;
        var now=DateTimeOffset.UtcNow;
        var rows=db.LiveTranscodingLeases.Where(x=>x.TenantId==tenant && x.Id==lease && x.WorkerId==worker && x.EndedUtc==null);
        if(string.Equals(reason, "Completed", StringComparison.Ordinal))
        {
            var ready=LiveRuntimeEndpoints.ReadyLeases(db,tenant,now);
            if(!await rows.AnyAsync(x=>x.ExpiresUtc>now && ready.Any(p=>p.Id==x.PublisherLeaseId && p.ChannelId==x.ChannelId),ct))
            {
                await rows.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now).SetProperty(x=>x.EndReason,"LeaseLost"),ct);
                await tx.CommitAsync(ct);return false;
            }
        }
        var changed=await rows
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now).SetProperty(x=>x.EndReason,reason),ct);
        await tx.CommitAsync(ct);return changed==1;
    }
}
