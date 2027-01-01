#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Bounded explicit operator conversion. Never trusts caller paths or playlist URLs.
// Output must go through the normal media upload and validation pipeline.
internal static class LiveRecordingConversion
{
    private static readonly SemaphoreSlim Slots=new(1,1);
    internal static void Map(RouteGroupBuilder group)=>
        group.MapPost("/channels/{channel:guid}/recordings/{recording:guid}/convert",Convert);

    internal static IReadOnlyList<string> Arguments(bool video)=>[
        "-nostdin","-v","error","-protocol_whitelist","file","-i",video?"v1_index.m3u8":"a1_index.m3u8",
        "-map_metadata","-1","-map_chapters","-1","-map",video?"0:v:0":"0:a:0",
        ..(video?new[]{"-map","0:a:0"}:Array.Empty<string>()),"-c","copy","-t","15","-fs","16777216",
        "-movflags","+faststart",video?"recording.mp4":"recording.m4a"];

    private static async Task<IResult> Convert(Guid tenant,Guid channel,Guid recording,StreamingDbContext db,LibraryDbContext library,
        MediaAssetDbContext assets,TenantPermissionService permissions,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Recording:ConversionEnabled"))return Results.NotFound();
        var policy=await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct);
        if(policy is not {Enabled:true,RecordingEnabled:true} ||
            !await permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct))return Results.NotFound();
        if(!await Slots.WaitAsync(0,ct))return Results.StatusCode(429);
        try
        {
            var row=await LiveRecordingPlayback.Eligible(db,tenant,channel,recording,DateTimeOffset.UtcNow).SingleOrDefaultAsync(ct);
            if(row?.ExportContentId is not Guid content)return Results.NotFound();
            if(!await library.Contents.AsNoTracking().AnyAsync(x=>x.Id==content && x.TenantId==tenant && x.Status=="Draft" && x.MediaKind==policy.MediaKind,ct))return Results.NotFound();
            // Optional storage services must not be inferred as request-body parameters in a storage-free host.
            var router=http.RequestServices.GetService<MediaStorageRouter>();
            var quota=http.RequestServices.GetService<MediaStorageQuota>();
            if(router is null || quota is null)return Results.StatusCode(503);
            var existingResult=await FindExistingAsync(assets,tenant,content,recording,ct);
            if(existingResult is not null)return existingResult;
            var path=LiveRenditionSnapshot.DirectoryFor(config["LiveStreaming:Recording:Root"],tenant,channel,row.PublisherLeaseId!.Value,row.GenerationId!.Value);
            if(path is null || !LiveRenditionSnapshot.SafeDirectory(path))return Results.NotFound();
            using var temp=LiveRenditionOutput.Create(recording);
            var video=string.Equals(policy.MediaKind, "Video", StringComparison.Ordinal);
            var copyError=await CopyArchiveAsync(path,temp,ct);
            if(copyError is not null)return copyError;
            if(!temp.Validate(false,video))return Results.BadRequest("Invalid archive graph.");
            var output=await ConvertArchiveAsync(temp,video,ct);
            if(output is null)return Results.BadRequest();
            if(await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is not {Enabled:true,RecordingEnabled:true} ||
                !await LiveRecordingPlayback.Eligible(db,tenant,channel,recording,DateTimeOffset.UtcNow).AnyAsync(x=>x.ExportContentId==content,ct))return Results.NotFound();
            await using var stream=output.OpenRead();
            return await MediaAssetEndpoints.UploadStream(tenant,content,recording,output.Name,video?"video/mp4":"audio/mp4",output.Length,stream,
                assets,library,router,quota,config,permissions,user,ct);
        }
        catch(InvalidDataException){return Results.BadRequest("Recording conversion failed.");}
        finally{Slots.Release();}
    }
    private static async Task<IResult?> CopyArchiveAsync(string path,LiveRenditionOutput temp,CancellationToken ct)
    {
        var entries=new DirectoryInfo(path).EnumerateFileSystemInfos().Take(41).ToArray();
        if(entries.Length>40 || entries.Any(x=>x is not FileInfo || !LiveRenditionSnapshot.ValidResource(x.Name)))return Results.BadRequest();
        foreach(var resource in entries.Select(entry=>entry.Name))
        {
            var bytes=await LiveRenditionSnapshot.ReadAsync(path,resource,ct);
            if(bytes is null)return Results.NotFound();
            await File.WriteAllBytesAsync(Path.Combine(temp.DirectoryPath,resource),bytes,ct);
        }
        return null;
    }

    private static async Task<FileInfo?> ConvertArchiveAsync(LiveRenditionOutput temp,bool video,CancellationToken ct)
    {
        await MediaProcessRunner.RunAsync("ffmpeg",Arguments(video),temp.DirectoryPath,TimeSpan.FromSeconds(20),ct);
        var name=video?"recording.mp4":"recording.m4a";
        var output=new FileInfo(Path.Combine(temp.DirectoryPath,name));
        if(!output.Exists || output.Length is <=0 or >16777216)return null;
        return output;
    }

    private static async Task<IResult?> FindExistingAsync(MediaAssetDbContext assets,Guid tenant,Guid content,Guid recording,CancellationToken ct)
    {
        // The recording ID is a deterministic asset ID, so a retry never creates a second asset.
        var existing=await assets.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==recording,ct);
        if(existing is not null)
            return existing.TenantId==tenant && existing.ContentId==content && !string.Equals(existing.Status, "Pending", StringComparison.Ordinal)
                ?Results.Ok(new{existing.Id,existing.Status,publicationAvailable=false}):Results.Conflict("Conversion requires reconciliation.");
        return null;
    }
}
