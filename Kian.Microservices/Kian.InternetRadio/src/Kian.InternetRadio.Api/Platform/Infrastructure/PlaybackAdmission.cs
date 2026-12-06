#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

internal static class PlaybackAdmission
{
    internal const int UserLimit=3;
    internal static async Task<bool> LockAsync(LibraryDbContext db,Guid tenant,long user,CancellationToken ct,bool tenantWide=false)
    {
        var transaction=db.Database.CurrentTransaction ?? throw new InvalidOperationException("Admission requires a transaction.");
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=transaction.GetDbTransaction();
        command.CommandText="DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @result;";
        command.CommandTimeout=5;
        var parameter=command.CreateParameter();
        parameter.ParameterName="@resource";parameter.DbType=DbType.String;
        parameter.Size=255;parameter.Value=tenantWide?$"kian:playback:{tenant:N}:all":$"kian:playback:{tenant:N}:{user.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        command.Parameters.Add(parameter);
        var result=await command.ExecuteScalarAsync(ct);
        return result is int code && code>=0;
    }
    internal static Task<int> CountAsync(LibraryDbContext db,Guid tenant,long user,DateTimeOffset now,CancellationToken ct)=>
        db.PlaybackSessions.CountAsync(x=>x.TenantId==tenant && x.UserId==user && x.EndedUtc==null && x.ExpiresUtc>now,ct);

    // All admission paths acquire tenant lock before user lock when enforcement is enabled.
    internal static bool Enforced(IConfiguration config)=>config.GetValue<bool>("PlaybackQuota:Enforce");
    internal static async Task<int?> TenantLimitAsync(IServiceProvider services,Guid tenant,DateTimeOffset now,CancellationToken ct)
    {
        var commercial=services.GetService<CommercialDbContext>();
        if(commercial is null)return null;
        var limits=await (from subscription in commercial.Subscriptions.AsNoTracking()
            join plan in commercial.Plans.AsNoTracking() on subscription.PlanId equals plan.Id
            where subscription.TenantId==tenant && subscription.Status=="Active" &&
                subscription.StartsUtc<=now && subscription.EndsUtc>now &&
                commercial.Invoices.Any(i=>i.TenantId==tenant && i.SubscriptionId==subscription.Id && i.Status=="Paid")
            select plan.ConcurrentSessions).Take(2).ToListAsync(ct);
        return limits.Count==1 && limits[0]>0?limits[0]:null;
    }
    internal static Task<int> TenantCountAsync(LibraryDbContext db,Guid tenant,DateTimeOffset now,CancellationToken ct)=>
        db.PlaybackSessions.CountAsync(x=>x.TenantId==tenant && x.EndedUtc==null && x.ExpiresUtc>now,ct);

    internal static async Task<IResult?> CheckTenantAsync(LibraryDbContext db,HttpContext http,IConfiguration config,Guid tenant,DateTimeOffset now,CancellationToken ct)
    {
        if(!Enforced(config))return null;
        var limit=await TenantLimitAsync(http.RequestServices,tenant,now,ct);
        if(limit is null)return Results.StatusCode(403);
        if(await TenantCountAsync(db,tenant,now,ct)>=limit.Value)return Results.Conflict("Tenant playback capacity reached.");
        return null;
    }

    internal static async Task<bool> DeliveryAllowedAsync(LibraryDbContext db,HttpContext http,IConfiguration config,Guid tenant,DateTimeOffset now,CancellationToken ct)
    {
        if(!Enforced(config))return true;
        var limit=await TenantLimitAsync(http.RequestServices,tenant,now,ct);
        return limit is not null && await TenantCountAsync(db,tenant,now,ct)<=limit.Value;
    }

    internal static bool IsContention(Exception error)=>
        error is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 1205 or 1222 or -2 ||
        error.InnerException is Microsoft.Data.SqlClient.SqlException inner && inner.Number is 1205 or 1222 or -2;
}
