using RabbitMQ.Client;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record WatermarkJob(Guid TenantId,Guid SessionId,Guid AssetId,Guid VariantId,string? Rendition,string Segment,string SourceHash,DateTimeOffset DeadlineUtc,Guid ReservationId,int Attempt=1);

public sealed class WatermarkJobQueue(ConnectionFactory factory,WatermarkQueueReservation reservations)
{
    public const string Queue="kian.watermark.render.v1";
    public const string Retry="kian.watermark.retry.v1";
    public const string Dead="kian.watermark.dead.v1";
    public static string Identity(WatermarkJob job)=>$"queue:v1:{job.TenantId:D}:{job.SessionId:D}:{job.AssetId:D}:{job.VariantId:D}:{job.Rendition??"root"}:{job.Segment}:{job.SourceHash}";
    public static async Task DeclareAsync(IChannel channel,CancellationToken ct)
    {
        await channel.QueueDeclareAsync(Dead,true,false,false,arguments:new Dictionary<string,object?>(StringComparer.Ordinal){
            ["x-max-length"]=10000,["x-message-ttl"]=86400000},cancellationToken:ct);
        await channel.QueueDeclareAsync(Retry,true,false,false,arguments:new Dictionary<string,object?>(StringComparer.Ordinal){
            ["x-max-length"]=1000,["x-overflow"]="reject-publish",["x-message-ttl"]=2000,
            ["x-dead-letter-exchange"]="",["x-dead-letter-routing-key"]=Queue},cancellationToken:ct);
        await channel.QueueDeclareAsync(Queue,true,false,false,arguments:new Dictionary<string,object?>(StringComparer.Ordinal){
            ["x-max-length"]=1000,["x-overflow"]="reject-publish",["x-message-ttl"]=45000,
            ["x-dead-letter-exchange"]="",["x-dead-letter-routing-key"]=Dead},cancellationToken:ct);
    }
    public async Task SubmitAsync(PlaybackSession session,Guid variant,string? rendition,string segment,string sourceHash,CancellationToken ct)
    {
        if(session.AssetId is null || session.ExpiresUtc<=DateTimeOffset.UtcNow) return;
        var now=DateTimeOffset.UtcNow;
        var deadline=now.AddSeconds(40);
        if(session.ExpiresUtc<deadline) deadline=session.ExpiresUtc;
        var job=new WatermarkJob(session.TenantId,session.Id,session.AssetId.Value,variant,rendition,segment,sourceHash,deadline,Guid.NewGuid());
        if(!await reservations.ReserveAsync(job,ct)) return;
        // Ambiguous broker outcomes retain the reservation until TTL rather than permit duplicate publication.
        await PublishAsync(job,Queue,ct);
    }
    public async Task PublishAsync(WatermarkJob job,string queue,CancellationToken ct)
    {
        if(!string.Equals(queue, Queue, StringComparison.Ordinal) && !string.Equals(queue, Retry, StringComparison.Ordinal)) throw new ArgumentOutOfRangeException(nameof(queue));
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        await using var connection=await factory.CreateConnectionAsync(timeout.Token);
        await using var channel=await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled:true,publisherConfirmationTrackingEnabled:true),timeout.Token);
        await DeclareAsync(channel,timeout.Token);
        await channel.BasicPublishAsync("",queue,mandatory:true,
            basicProperties:new BasicProperties {Persistent=true,ContentType="application/json",
                MessageId=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Identity(job))))},
            body:JsonSerializer.SerializeToUtf8Bytes(job),cancellationToken:timeout.Token);
    }
}
