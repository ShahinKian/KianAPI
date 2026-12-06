#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

internal static class PlaybackAdmission
{
    internal const int UserLimit=3;
    internal static async Task<bool> LockAsync(LibraryDbContext db,Guid tenant,long user,CancellationToken ct)
    {
        var transaction=db.Database.CurrentTransaction ?? throw new InvalidOperationException("Admission requires a transaction.");
        await using var command=db.Database.GetDbConnection().CreateCommand();
        command.Transaction=transaction.GetDbTransaction();
        command.CommandText="DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=3000; SELECT @result;";
        command.CommandTimeout=5;
        var parameter=command.CreateParameter();
        parameter.ParameterName="@resource";parameter.DbType=DbType.String;
        parameter.Size=255;parameter.Value=$"kian:playback:{tenant:N}:{user.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        command.Parameters.Add(parameter);
        var result=await command.ExecuteScalarAsync(ct);
        return result is int code && code>=0;
    }
    internal static Task<int> CountAsync(LibraryDbContext db,Guid tenant,long user,DateTimeOffset now,CancellationToken ct)=>
        db.PlaybackSessions.CountAsync(x=>x.TenantId==tenant && x.UserId==user && x.EndedUtc==null && x.ExpiresUtc>now,ct);

    internal static bool IsContention(Exception error)=>
        error is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 1205 or 1222 or -2 ||
        error.InnerException is Microsoft.Data.SqlClient.SqlException inner && inner.Number is 1205 or 1222 or -2;
}
