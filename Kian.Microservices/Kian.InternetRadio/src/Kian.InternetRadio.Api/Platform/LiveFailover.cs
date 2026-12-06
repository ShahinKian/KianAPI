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

    // Only the absence of an open lease permits another source to publish. A stale
    // heartbeat is insufficient proof that the old media transport has disconnected.
    internal static async Task RecordAdmissionAsync(StreamingDbContext db,LivePublisherLease current,DateTimeOffset now,CancellationToken ct)
    {
        var previous=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.TenantId==current.TenantId &&
            x.ChannelId==current.ChannelId && x.EndedUtc!=null && x.Id!=current.Id)
            .OrderByDescending(x=>x.StartedUtc).ThenByDescending(x=>x.Id).FirstOrDefaultAsync(ct);
        db.LiveFailoverEvents.Add(new LiveFailoverEvent{TenantId=current.TenantId,ChannelId=current.ChannelId,
            PublisherLeaseId=current.Id,PreviousPublisherLeaseId=previous?.Id,SourceId=current.SourceId,
            PreviousSourceId=previous?.SourceId,OccurredUtc=now,
            Kind=previous is null?"Initial":previous.SourceId==current.SourceId?"Reconnect":"SourceChanged"});
    }
}
