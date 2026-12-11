#nullable enable
using System.Security.Cryptography;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
// Contract for an external media engine. A lease is permission to publish, not evidence of media flow.
internal interface ILiveStreamingEngine
{
    Task<Guid?> AdmitAsync(Guid tenant,Guid channel,Guid source,long engine,string key,CancellationToken ct);
    Task<bool> RenewAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct);
    Task<bool> EndAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct);
}
internal sealed class LiveStreamingEngine(StreamingDbContext db):ILiveStreamingEngine
{
    public Task<Guid?> AdmitAsync(Guid tenant,Guid channel,Guid source,long engine,string key,CancellationToken ct)=>AdmitAsync(tenant,channel,source,engine,key,ct,null);
    internal async Task<Guid?> AdmitAsync(Guid tenant,Guid channel,Guid source,long engine,string key,CancellationToken ct,Guid? connectionId,int windowSeconds=30,bool supervised=false)
    {
        if(!PublisherWindowPolicy.Valid(windowSeconds,connectionId is not null && connectionId!=Guid.Empty,supervised) || connectionId==Guid.Empty)return null;
        if(engine<=0 || key is null || key.Length!=64)return null;
        byte[] raw;
        try{raw=Convert.FromHexString(key);}catch(FormatException){return null;}
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            if(!await LiveFailover.LockAsync(db,tenant,channel,ct))return null;
            var now=DateTimeOffset.UtcNow;
            var credential=await db.LiveIngestCredentials.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ChannelId==channel &&
                x.SourceId==source && x.RevokedUtc==null && x.ExpiresUtc>now,ct);
            if(credential is null || !CryptographicOperations.FixedTimeEquals(credential.Digest,SHA256.HashData(raw)) ||
                !await Enabled(tenant,channel,source,ct))return null;
            var open=db.LivePublisherLeases.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.EndedUtc==null);
            await open.Where(x=>x.ExpiresUtc<=now || (x.ConnectionId==null && !db.LiveIngestCredentials.Any(c=>c.Id==x.CredentialId && c.RevokedUtc==null && c.ExpiresUtc>now)))
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now).SetProperty(x=>x.EndReason,"Expired").SetProperty(x=>x.LastReadyUtc,(DateTimeOffset?)null),ct);
            if(await open.AnyAsync(ct))return null;
            var row=new LivePublisherLease{TenantId=tenant,ChannelId=channel,SourceId=source,CredentialId=credential.Id,
                EngineActorId=engine,ConnectionId=connectionId,StartedUtc=now,ExpiresUtc=PublisherWindowPolicy.Deadline(now,credential.ExpiresUtc,windowSeconds)};
            db.LivePublisherLeases.Add(row);await db.SaveChangesAsync(ct);
            await LiveFailover.RecordAdmissionAsync(db,row,now,ct);await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);return row.Id;
        }
        finally{CryptographicOperations.ZeroMemory(raw);}
    }
    private async Task<bool> Enabled(Guid tenant,Guid channel,Guid source,CancellationToken ct)=>
        await db.LiveChannelRows.AnyAsync(x=>x.TenantId==tenant && x.Id==channel && x.Enabled,ct) &&
        await db.LiveSourceRows.AnyAsync(x=>x.ChannelId==channel && x.Id==source && x.Enabled && (x.Protocol=="RTMP" || x.Protocol=="SRT"),ct);
    public async Task<bool> RenewAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        var row=await db.LivePublisherLeases.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==lease &&
            x.EngineActorId==engine && x.ConnectionId==null && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(row is null)return false;
        var credential=await db.LiveIngestCredentials.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==row.CredentialId && x.TenantId==tenant &&
            x.ChannelId==channel && x.SourceId==row.SourceId && x.RevokedUtc==null && x.ExpiresUtc>now,ct);
        if(credential is null || !await Enabled(tenant,channel,row.SourceId,ct))return false;
        row.ExpiresUtc=now.AddSeconds(30);
        if(row.ExpiresUtc>credential.ExpiresUtc)row.ExpiresUtc=credential.ExpiresUtc;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
    public async Task<bool> EndAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct)=>
        await db.LivePublisherLeases.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==lease &&
            x.EngineActorId==engine && x.ConnectionId==null && x.EndedUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow).SetProperty(x=>x.EndReason,"Released").SetProperty(x=>x.LastReadyUtc,(DateTimeOffset?)null),ct)>0;
}
