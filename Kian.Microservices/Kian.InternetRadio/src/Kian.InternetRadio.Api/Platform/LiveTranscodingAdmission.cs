#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kian.InternetRadio.Api.Platform;

// Internal control-plane foundation. A reservation is not proof of running media.
internal sealed class LiveTranscodingAdmission(StreamingDbContext db)
{
    internal async Task<Guid?> ClaimAsync(Guid tenant,Guid channel,Guid publisher,Guid worker,int units,int globalLimit,int tenantLimit,CancellationToken ct)
    {
        if(tenant==Guid.Empty || channel==Guid.Empty || publisher==Guid.Empty || worker==Guid.Empty ||
            units is <1 or >64 || globalLimit is <1 or >4096 || tenantLimit<1 || tenantLimit>globalLimit)return null;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        // All workers sharing this database serialize global admission using a fixed resource.
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=tx.GetDbTransaction();
        command.CommandText="DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'kian:live-transcoding:global',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @r;";
        command.CommandTimeout=5;
        if(await command.ExecuteScalarAsync(ct) is not int code || code<0)return null;
        var now=DateTimeOffset.UtcNow;
        var ready=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now)
            .SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==publisher,ct);
        if(ready is null)return null;
        var expires=now.AddSeconds(10);
        if(expires>ready.ExpiresUtc)expires=ready.ExpiresUtc;
        if(expires<=now)return null;
        var open=db.LiveTranscodingLeases.Where(x=>x.EndedUtc==null);
        await open.Where(x=>x.ExpiresUtc<=now).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now),ct);
        if(await open.AnyAsync(x=>x.PublisherLeaseId==publisher,ct))return null;
        var total=await open.SumAsync(x=>(int?)x.Units,ct)??0;
        var local=await open.Where(x=>x.TenantId==tenant).SumAsync(x=>(int?)x.Units,ct)??0;
        if(units>globalLimit-total || units>tenantLimit-local)return null;
        var row=new LiveTranscodingLease{TenantId=tenant,ChannelId=channel,PublisherLeaseId=publisher,WorkerId=worker,
            Units=units,StartedUtc=now,ExpiresUtc=expires};
        db.LiveTranscodingLeases.Add(row);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return row.Id;
    }

    internal async Task<bool> IsCurrentAsync(Guid tenant,Guid channel,Guid publisher,Guid lease,Guid worker,CancellationToken ct,Guid? source=null)
    {
        var now=DateTimeOffset.UtcNow;
        return await db.LiveTranscodingLeases.AsNoTracking().AnyAsync(x=>x.Id==lease && x.TenantId==tenant &&
            x.ChannelId==channel && x.PublisherLeaseId==publisher && x.WorkerId==worker && x.EndedUtc==null && x.ExpiresUtc>now,ct)
            && await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).AnyAsync(x=>x.Id==publisher && x.ChannelId==channel && (source==null || x.SourceId==source),ct);
    }

    internal async Task<bool> ReleaseAsync(Guid tenant,Guid lease,Guid worker,CancellationToken ct)=>
        await db.LiveTranscodingLeases.Where(x=>x.TenantId==tenant && x.Id==lease && x.WorkerId==worker && x.EndedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct)==1;
}
