#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class PlaybackPreferenceEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/me/playback",Read);
        group.MapPut("/me/playback",Save);
    }
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static IQueryable<PlaybackPreference> Own(TenantProfileDbContext db,Guid tenant,long actor)=>
        db.PlaybackPreferences.Where(x=>x.TenantId==tenant && x.UserId==actor);
    private static async Task<IResult> Read(Guid tenant,TenantProfileDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var row=await Own(db,tenant,actor).AsNoTracking().SingleOrDefaultAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {audioCulture=row?.AudioCulture,subtitleCulture=row?.SubtitleCulture,
            subtitleMode=row?.SubtitleMode??"Auto",audioDescription=row?.AudioDescription??false,rowVersion=row?.RowVersion});
    }
    public sealed record Request(string? AudioCulture,string? SubtitleCulture,string SubtitleMode,bool AudioDescription,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,TenantProfileDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var audio=LocalePolicy.CanonicalCulture(input.AudioCulture);
        var subtitle=LocalePolicy.CanonicalCulture(input.SubtitleCulture);
        if((input.AudioCulture is not null && audio is null) || (input.SubtitleCulture is not null && subtitle is null) ||
            input.SubtitleMode is not ("Auto" or "Off" or "Subtitles" or "Captions" or "Forced") ||
            (input.RowVersion is not null && input.RowVersion.Length!=8)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await Own(db,tenant,actor).SingleOrDefaultAsync(ct);
        if(row is null)
        {
            if(input.RowVersion is not null) return LocalizedProblem.Error("version_conflict",Results.Conflict());
            row=new PlaybackPreference{TenantId=tenant,UserId=actor}; db.PlaybackPreferences.Add(row);
        }
        else if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return LocalizedProblem.Error("version_conflict",Results.Conflict());
        row.AudioCulture=audio; row.SubtitleCulture=subtitle; row.SubtitleMode=input.SubtitleMode;
        row.AudioDescription=input.AudioDescription; row.UpdatedUtc=DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {row.AudioCulture,row.SubtitleCulture,row.SubtitleMode,row.AudioDescription,row.RowVersion});
    }
}
