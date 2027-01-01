#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class NotificationEndpoints
{
    internal static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/notifications").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapGet("/",List);g.MapPut("/{notification:guid}/read",MarkRead);
        g.MapPut("/dispatch/{notification:guid}",Dispatch).RequireAuthorization("PlatformAdmin");
    }
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static Task<bool> Member(Guid tenant,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)=>
        access.MemberCompanies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> List(Guid tenant,NotificationDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25,bool unreadOnly=false)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Member(tenant,access,user,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var actor=Actor(user);
        var query=db.Inbox.AsNoTracking().Where(x=>x.TenantId==tenant&&x.RecipientId==actor);
        var unread=await query.CountAsync(x=>x.ReadUtc==null,ct);
        var items=await query.Where(x=>!unreadOnly||x.ReadUtc==null).OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size).Select(x=>new{x.Id,x.Title,x.Body,x.CreatedUtc,x.ReadUtc}).ToListAsync(ct);
        return Results.Ok(new{items,page,size,unreadCount=unread});
    }
    private static async Task<IResult> MarkRead(Guid tenant,Guid notification,NotificationDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Member(tenant,access,user,ct))return Results.NotFound();
        var actor=Actor(user);var now=DateTimeOffset.UtcNow;
        var query=db.Inbox.Where(x=>x.TenantId==tenant&&x.Id==notification&&x.RecipientId==actor);
        if(!await query.AnyAsync(ct))return Results.NotFound();
        await query.Where(x=>x.ReadUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ReadUtc,(DateTimeOffset?)now),ct);
        return Results.NoContent();
    }
    public sealed record DispatchInput(long RecipientId,string Title,string Body);
    private static async Task<IResult> Dispatch(Guid tenant,Guid notification,DispatchInput input,NotificationDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Member(tenant,access,user,ct))return Results.NotFound();
        var actor=Actor(user);
        if(notification==Guid.Empty||input.RecipientId<=0||string.IsNullOrWhiteSpace(input.Title)||input.Title.Length>200||
            string.IsNullOrWhiteSpace(input.Body)||input.Body.Length>2000)return Results.BadRequest();
        if(!await access.MemberCompanies(user).AnyAsync(x=>x.PublicId==tenant&&x.CompanyUsers.Any(y=>y.UserId==input.RecipientId),ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var old=await db.Inbox.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.Id==notification,ct);
        if(old is not null)return old.SenderId==actor&&old.RecipientId==input.RecipientId&&string.Equals(old.Title, input.Title, StringComparison.Ordinal)&&string.Equals(old.Body, input.Body, StringComparison.Ordinal)?Results.NoContent():Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        if(await db.Inbox.CountAsync(x=>x.TenantId==tenant&&x.RecipientId==input.RecipientId,ct)>=10000)return Results.Conflict("Inbox capacity reached.");
        var since=now.AddHours(-1);
        if(await db.Inbox.CountAsync(x=>x.TenantId==tenant&&x.SenderId==actor&&x.CreatedUtc>=since,ct)>=100)return Results.StatusCode(429);
        db.Inbox.Add(new InboxNotification{TenantId=tenant,Id=notification,SenderId=actor,RecipientId=input.RecipientId,Title=input.Title,Body=input.Body,CreatedUtc=now});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
}
