#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kian.InternetRadio.Api.Platform;

// Channel-scoped serialization, backed by the existing unique open-publisher index.
internal static class LiveFailover
{
    internal static async Task<bool> LockAsync(StreamingDbContext db,Guid tenant,Guid channel,CancellationToken ct)
    {
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Publisher transaction required.");
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=transaction.GetDbTransaction();
        command.CommandText="DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @r;";
        command.CommandTimeout=5;
        var parameter=command.CreateParameter();
        parameter.ParameterName="@resource";parameter.DbType=DbType.String;parameter.Size=255;
        parameter.Value=$"kian:live-publisher:{tenant:N}:{channel:N}";command.Parameters.Add(parameter);
        return await command.ExecuteScalarAsync(ct) is int code && code>=0;
    }

    // Called only by the authenticated local media supervisor after an observed connection disappears.
    internal static async Task<bool> ConfirmDisconnectedAsync(StreamingDbContext db,Guid tenant,Guid channel,Guid source,
        Guid connection,long engine,CancellationToken ct)
    {
        if(tenant==Guid.Empty || channel==Guid.Empty || source==Guid.Empty || connection==Guid.Empty || engine<=0)return false;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        if(!await LockAsync(db,tenant,channel,ct))return false;
        var now=DateTimeOffset.UtcNow;
        var rows=db.LivePublisherLeases.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.SourceId==source &&
            x.ConnectionId==connection && x.EngineActorId==engine);
        var changed=await rows.Where(x=>x.EndedUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now)
            .SetProperty(x=>x.LastReadyUtc,(DateTimeOffset?)null).SetProperty(x=>x.EndReason,"Disconnected"),ct);
        var known=changed==1 || await rows.AnyAsync(x=>x.EndedUtc!=null,ct);
        await tx.CommitAsync(ct);return known;
    }

    // Only the absence of an open lease permits another source to publish. A stale
    // heartbeat is insufficient proof that the old media transport has disconnected.
    internal static async Task RecordAdmissionAsync(StreamingDbContext db,LivePublisherLease current,DateTimeOffset now,CancellationToken ct)
    {
        var previous=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.TenantId==current.TenantId &&
            x.ChannelId==current.ChannelId && x.EndedUtc!=null && x.Id!=current.Id)
            .OrderByDescending(x=>x.StartedUtc).ThenByDescending(x=>x.Id).FirstOrDefaultAsync(ct);
        string kind;
        if(previous is null)kind="Initial";
        else kind=previous.SourceId==current.SourceId?"Reconnect":"SourceChanged";
        db.LiveFailoverEvents.Add(new LiveFailoverEvent{TenantId=current.TenantId,ChannelId=current.ChannelId,
            PublisherLeaseId=current.Id,PreviousPublisherLeaseId=previous?.Id,SourceId=current.SourceId,
            PreviousSourceId=previous?.SourceId,OccurredUtc=now,
            Kind=kind});
    }
}
