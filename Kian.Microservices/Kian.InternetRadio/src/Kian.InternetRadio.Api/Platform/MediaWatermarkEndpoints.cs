using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaWatermarkEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-watermark")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapGet("/",Read);
        g.MapPut("/",Save);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Read(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.WatermarkPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        return row is null?Results.Ok(new { enabled=false }):Results.Ok(row);
    }
    public sealed record Request(bool Enabled,string Text,string Position,int OpacityPercent,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var requested=new MediaWatermarkPolicy { TenantId=tenant,Enabled=input.Enabled,Text=input.Text,
            Position=input.Position,OpacityPercent=input.OpacityPercent };
        if(!VideoWatermarkFilter.Valid(requested)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.WatermarkPolicies.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(row is null) { row=requested; db.WatermarkPolicies.Add(row); }
        else { row.Enabled=requested.Enabled; row.Text=requested.Text; row.Position=requested.Position;
            row.OpacityPercent=requested.OpacityPercent; row.Revision=Guid.NewGuid(); }
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
}
