#nullable enable
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveAudienceQuota
{
    // Serialize admission and renewal per tenant across API replicas, using the streaming SQL transaction.
    internal static async Task<bool> LockAsync(StreamingDbContext db,Guid tenant,CancellationToken ct)
    {
        var transaction=db.Database.CurrentTransaction ?? throw new InvalidOperationException("Live admission requires a transaction.");
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=transaction.GetDbTransaction();
        command.CommandText="DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @result;";
        command.CommandTimeout=5;
        var parameter=command.CreateParameter();
        parameter.ParameterName="@resource";parameter.DbType=DbType.String;
        parameter.Size=255;parameter.Value=$"kian:live-audience:{tenant:N}";
        command.Parameters.Add(parameter);
        var result=await command.ExecuteScalarAsync(ct);
        return result is int code && code>=0;
    }
    // Deliberately separate quota pool from VOD; cross-database combined admission is not atomic.
    internal static async Task<IResult?> CheckAsync(StreamingDbContext db,HttpContext http,Guid tenant,DateTimeOffset now,bool newSession,CancellationToken ct)
    {
        var config=http.RequestServices.GetRequiredService<IConfiguration>();
        if(!config.GetValue<bool>("LiveStreaming:AudienceQuota:Enforce"))return null;
        var limit=await PlaybackAdmission.TenantLimitAsync(http.RequestServices,tenant,now,ct);
        if(limit is null)return Results.StatusCode(403);
        var count=await db.LiveAudienceSessions.CountAsync(x=>x.TenantId==tenant && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(newSession?count>=limit.Value:count>limit.Value)return Results.Conflict("Tenant live audience capacity reached.");
        return null;
    }
}
