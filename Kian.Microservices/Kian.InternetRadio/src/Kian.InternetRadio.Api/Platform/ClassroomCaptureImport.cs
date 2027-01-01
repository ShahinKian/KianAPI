#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Bounded local-volume import pilot. The volume is trusted, private, immutable after Egress completion.
internal static class ClassroomCaptureImport
{
    internal const int Limit=20*1024*1024;
    internal const long StreamingLimit=2L*1024*1024*1024;
    private static readonly SemaphoreSlim Slots=new(1,1);
    internal static void Map(RouteGroupBuilder room)=>room.MapPost("/capture/import/{recording:guid}",Import);
    internal static string? SourcePath(string? root,Guid tenant,Guid course,Guid session,Guid capture)
    {
        if(string.IsNullOrWhiteSpace(root)||!Path.IsPathFullyQualified(root)||tenant==Guid.Empty||course==Guid.Empty||session==Guid.Empty||capture==Guid.Empty)return null;
        return Path.Combine(Path.GetFullPath(root),"classroom",tenant.ToString("N"),course.ToString("N"),session.ToString("N"),capture.ToString("N")+".mp4");
    }
    internal static async Task<byte[]?> ReadSource(string path,long expected,CancellationToken ct)
    {
        if(expected is <=0 or >Limit || !LiveRenditionSnapshot.SafeDirectory(Path.GetDirectoryName(path)!))return null;
        var file=new FileInfo(path);
        if(!file.Exists||file.Attributes.HasFlag(FileAttributes.ReparsePoint)||file.Length!=expected)return null;
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(stream.Length!=expected)return null;
        var bytes=new byte[(int)expected];await stream.ReadExactlyAsync(bytes,ct);
        if(stream.ReadByte()!=-1)return null;
        // Only a preliminary ISO BMFF signature; the normal processor must validate the entire file.
        if(bytes.Length<12||bytes[4]!=(byte)'f'||bytes[5]!=(byte)'t'||bytes[6]!=(byte)'y'||bytes[7]!=(byte)'p')return null;
        return bytes;
    }
    // The operator must make completed files immutable and mount the source volume read-only.
    internal static async Task<FileStream?> OpenSource(string path,long expected,CancellationToken ct)
    {
        if(expected is <12 or >StreamingLimit || !LiveRenditionSnapshot.SafeDirectory(Path.GetDirectoryName(path)!))return null;
        var file=new FileInfo(path);
        if(!file.Exists||file.Attributes.HasFlag(FileAttributes.ReparsePoint)||file.Length!=expected)return null;
        var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        try
        {
            if(stream.Length!=expected){await stream.DisposeAsync();return null;}
            var header=new byte[12];await stream.ReadExactlyAsync(header,ct);
            if(header[4]!=102||header[5]!=116||header[6]!=121||header[7]!=112){await stream.DisposeAsync();return null;}
            stream.Position=0;return stream;
        }
        catch{await stream.DisposeAsync();throw;}
    }
    private static async Task<IResult> Import(Guid tenant,Guid course,Guid session,Guid recording,LearningDbContext db,LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:CaptureImportEnabled")||!config.GetValue<bool>("Learning:Interactive:RecordingImportEnabled"))return Results.NotFound();
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"}||
            !await permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.Id==session&&x.Status!="Cancelled"&&x.EndsUtc<=now,ct))return Results.NotFound();
        var captures=db.ClassroomCaptures.Where(x=>x.TenantId==tenant&&x.CourseId==course&&x.SessionId==session);
        var capture=await captures.AsNoTracking().SingleOrDefaultAsync(ct);
        var recordings=db.ClassroomRecordings.Where(x=>x.TenantId==tenant&&x.CourseId==course&&x.SessionId==session&&x.Id==recording&&x.Status=="Requested"&&x.WithdrawnUtc==null&&x.RetainUntilUtc>now);
        var row=await recordings.AsNoTracking().SingleOrDefaultAsync(ct);
        if(capture is null||capture.TerminalStatus!=3||capture.ReportedBytes is not long length||row is null)return Results.NotFound();
        var streaming=config.GetValue<bool>("Learning:Interactive:CaptureStreamingImportEnabled");
        if(length<=0 || length>(streaming?StreamingLimit:Limit))return Results.StatusCode(413);
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant&&x.Id==row.ContentId&&x.ClassroomPrivate&&x.Status=="Draft"&&x.MediaKind=="Video",ct))return Results.NotFound();
        var assets=http.RequestServices.GetService<MediaAssetDbContext>();var router=http.RequestServices.GetService<MediaStorageRouter>();var quota=http.RequestServices.GetService<MediaStorageQuota>();
        if(assets is null||router is null||quota is null)return Results.StatusCode(503);
        if(!await Slots.WaitAsync(0,ct))return Results.StatusCode(429);
        try
        {
            return await ImportReservedAsync(tenant,course,session,recording,db,library,access,permissions,user,config,ct,capture,row,length,streaming,captures,recordings,assets,router,quota);
        }
        finally{Slots.Release();}
    }

    private static async Task<IResult> ImportReservedAsync(Guid tenant,Guid course,Guid session,Guid recording,LearningDbContext db,LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,IConfiguration config,CancellationToken ct,ClassroomCapture capture,ClassroomRecording row,long length,bool streaming,IQueryable<ClassroomCapture> captures,IQueryable<ClassroomRecording> recordings,MediaAssetDbContext assets,MediaStorageRouter router,MediaStorageQuota quota)
    {
        if(capture.ImportRecordingId.HasValue&&capture.ImportRecordingId!=recording)return Results.Conflict();
        var existing=await assets.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==capture.Id,ct);
        var durable=streaming && length>Limit && config.GetValue<bool>("Learning:Interactive:CaptureMultipartEnabled") &&
            config.GetValue<bool>("Learning:Interactive:CaptureDurableMultipartEnabled");
        var existingResult=await CheckExistingAsync(assets,existing,capture.ImportRecordingId,recording,tenant,row.ContentId,length,durable,capture.Id,ct);
        if(existingResult is not null)return existingResult;
        var path=SourcePath(config["Learning:Interactive:CaptureImportRoot"],tenant,course,session,capture.Id);
        if(path is null)return Results.StatusCode(503);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(30));
        var transfer=timeout.Token;
        FileStream? source;
        try{source=await OpenSource(path,length,transfer);}catch(IOException){return Results.NotFound();}catch(UnauthorizedAccessException){return Results.NotFound();}
        if(source is null)return Results.BadRequest("Capture source failed preliminary validation.");
        await using var stream=source;
        var digest=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,transfer)).ToLowerInvariant();
        if(stream.Length!=length)return Results.Conflict("Source changed.");
        stream.Position=0;
        var reservationError=await ReserveImportAsync(db,recordings,captures,capture.Id,recording,durable,ct);
        if(reservationError is not null)return reservationError;
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant&&x.Id==row.ContentId&&x.ClassroomPrivate&&x.Status=="Draft",ct))return Results.Conflict();
        return await MediaAssetEndpoints.UploadStream(tenant,row.ContentId,capture.Id,"classroom-recording.mp4","video/mp4",length,stream,assets,library,router,quota,config,permissions,user,transfer,streaming?StreamingLimit:Limit,digest,streaming && length>Limit && config.GetValue<bool>("Learning:Interactive:CaptureMultipartEnabled"),token=>StillAllowedAsync(db,library,access,permissions,user,tenant,course,session,recording,capture.Id,row.ContentId,recordings,captures,token));
    }

    private static async Task<IResult?> ReserveImportAsync(LearningDbContext db,IQueryable<ClassroomRecording> recordings,IQueryable<ClassroomCapture> captures,Guid captureId,Guid recording,bool durable,CancellationToken ct)
    {
        await using(var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct))
        {
            if(!await recordings.AnyAsync(x=>x.RetainUntilUtc>DateTimeOffset.UtcNow,ct))return Results.NotFound();
            var changed=await captures.Where(x=>x.Id==captureId&&x.TerminalStatus==3&&x.ImportRecordingId==null)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ImportRecordingId,(Guid?)recording).SetProperty(x=>x.ImportReservedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
            if(changed!=1 && (!durable || !await captures.AnyAsync(x=>x.Id==captureId && x.TerminalStatus==3 && x.ImportRecordingId==recording,ct)))
                return Results.Conflict("Import already reserved; reconcile before retry.");
            await tx.CommitAsync(ct);
        }
        return null;
    }

    private static async Task<bool> StillAllowedAsync(LearningDbContext db,LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,Guid course,Guid session,Guid recording,Guid captureId,Guid contentId,IQueryable<ClassroomRecording> recordings,IQueryable<ClassroomCapture> captures,CancellationToken ct)
    {
        var current=DateTimeOffset.UtcNow;
        return await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is {Status:"Published"} &&
            await permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct) &&
            await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status!="Cancelled" && x.EndsUtc<=current,ct) &&
            await recordings.AnyAsync(x=>x.RetainUntilUtc>current,ct) &&
            await captures.AnyAsync(x=>x.Id==captureId && x.ImportRecordingId==recording && x.TerminalStatus==3,ct) &&
            await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==contentId && x.ClassroomPrivate && x.Status=="Draft",ct);
    }

    private static async Task<IResult?> CheckExistingAsync(MediaAssetDbContext assets,MediaAsset? existing,Guid? importRecordingId,Guid recording,Guid tenant,Guid contentId,long length,bool durable,Guid captureId,CancellationToken ct)
    {
        if(existing is not null)
        {
            if(importRecordingId!=recording || existing.TenantId!=tenant || existing.ContentId!=contentId || existing.SizeBytes!=length)
                return Results.Conflict("Import requires reconciliation.");
            if(existing.Status is "Uploaded" or "Ready")return Results.Ok(new{existing.Id,existing.Status,publicationAvailable=false});
            if(!durable || !string.Equals(existing.Status, "Pending", StringComparison.Ordinal) || !await assets.MultipartUploads.AnyAsync(x=>x.TenantId==tenant && x.AssetId==captureId && x.ServerSourceSha256!=null,ct))
                return Results.Conflict("Import requires reconciliation.");
        }
        return null;
    }
}
