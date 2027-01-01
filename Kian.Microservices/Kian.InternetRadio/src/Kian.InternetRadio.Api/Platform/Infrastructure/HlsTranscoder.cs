using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsTranscoder(MediaStorageRouter router, IConfiguration config)
{
    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static void Record(MediaVariant variant,MediaTrack track,string rendition,bool isDefault)
    {
        variant.Tracks.Add(new MediaVariantTrack
        {
            TenantId=variant.TenantId,AssetId=variant.AssetId,VariantId=variant.Id,Rendition=rendition,
            SourceIndex=track.Index,Kind=track.Kind,Language=track.Language,IsDefault=isDefault,
            Original=track.Original,Dubbed=track.Dubbed,AudioDescription=track.AudioDescription,
            HearingImpaired=track.HearingImpaired,Forced=track.Forced
        });
    }

    public async Task<MediaVariant> CreateAsync(MediaAsset asset, string input, CancellationToken ct, long byteBudget = long.MaxValue, IReadOnlyList<MediaTrack>? tracks = null, MediaWatermarkPolicy? watermark = null,string? logoPath = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), "kian-hls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var variant = new MediaVariant { TenantId = asset.TenantId, AssetId = asset.Id, CreatedUtc = DateTimeOffset.UtcNow, StorageLocationCode=asset.StorageLocationCode };
        var (storage,options)=router.Resolve(variant.StorageLocationCode);
        variant.ObjectPrefix = $"tenants/{asset.TenantId:D}/assets/{asset.Id:D}/hls/{variant.Id:D}/";
        var uploaded = new List<string>();
        try
        {
            var audioTracks=(tracks??[]).Where(x=>string.Equals(x.Kind, "audio", StringComparison.Ordinal)).Take(8).ToArray();
            var separateAudio=config.GetValue<bool>("MediaWorker:MultipleAudioEnabled") && audioTracks.Length>1;
            if (asset.ContentType.StartsWith("video/", StringComparison.Ordinal))
            {
                await CreateVideoAsync(asset,input,dir,variant,uploaded,tracks,audioTracks,separateAudio,watermark,logoPath,byteBudget,ct);
            }
            else if (separateAudio)
            {
                await CreateSeparateAudioAsync(input,dir,variant,uploaded,audioTracks,byteBudget,ct);
            }
            else
            {
                await EncodeAsync(input,dir,null,ct,audioTracks.FirstOrDefault()?.Index);
                await UploadPlaylistAsync(dir,"",variant,uploaded,ct,byteBudget);
            }
            return variant;
        }
        catch
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            foreach (var key in uploaded)
            {
                try { await storage.DeleteObjectAsync(new DeleteObjectRequest { BucketName=options.Bucket, Key=key },cleanup.Token); }
                catch { if (cleanup.IsCancellationRequested) break; }
            }
            throw;
        }
        finally { Directory.Delete(dir,recursive:true); }
    }

    private async Task EncodeAsync(string input,string directory,HlsRenditionProfile? profile,CancellationToken ct,int? audioIndex=null,bool videoOnly=false,MediaWatermarkPolicy? watermark=null,string? logoPath=null)
    {
        var args = new List<string> { "-nostdin","-v","error","-protocol_whitelist","file,pipe",
            "-i",input };
        if(profile is not null && logoPath is not null) args.AddRange(["-i",logoPath]);
        args.AddRange(["-map_metadata","-1","-map_chapters","-1"]);
        if (profile is not null)
        {
            if(logoPath is null) args.AddRange(["-map","0:v:0"]);
            if (!videoOnly) args.AddRange(["-map","0:a:0?"]);
            var filter=$"scale={Number(profile.Width)}:{Number(profile.Height)}:force_original_aspect_ratio=decrease:force_divisible_by=2,pad={Number(profile.Width)}:{Number(profile.Height)}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30";
            if(watermark?.Enabled==true && !string.IsNullOrWhiteSpace(watermark.Text)) filter+=","+await VideoWatermarkFilter.BuildAsync(watermark,directory,ct);
            if(logoPath is not null && watermark is not null) args.AddRange(["-filter_complex",VideoWatermarkFilter.LogoGraph(watermark,profile.Width,profile.Height,filter),"-map","[out]"]);
            else args.AddRange(["-vf",filter]);
            args.AddRange([
                "-c:v","libx264","-pix_fmt","yuv420p","-preset","fast",
                "-b:v",Number(profile.VideoKbps)+"k","-maxrate",Number(profile.VideoKbps)+"k",
                "-bufsize",Number(profile.VideoKbps*2)+"k","-sc_threshold","0","-g","180","-keyint_min","180","-flags","+cgop",
                "-force_key_frames","expr:gte(t,n_forced*6)"]);
        }
        else args.AddRange(["-map",audioIndex.HasValue?"0:"+Number(audioIndex.Value):"0:a:0","-vn"]);
        if (!videoOnly) args.AddRange(["-c:a","aac","-b:a","128k"]);
        args.AddRange(["-f","hls","-hls_time","6","-hls_playlist_type","vod",
            "-hls_flags","independent_segments","-hls_segment_filename","seg%06d.ts","index.m3u8"]);
        await MediaProcessRunner.RunAsync("ffmpeg",args,directory,
            TimeSpan.FromMinutes(Math.Clamp(config.GetValue("MediaWorker:EncodeTimeoutMinutes",120),15,720)),ct);
    }

    private static async Task EncodeSubtitleAsync(string input,string directory,int index,long duration,CancellationToken ct)
    {
        if (duration<=0) throw new InvalidDataException("Missing subtitle timeline.");
        await MediaProcessRunner.RunAsync("ffmpeg",new[]{"-nostdin","-v","error","-protocol_whitelist","file,pipe",
            "-i",input,"-map","0:"+Number(index),"-c:s","webvtt","seg000000.vtt"},directory,TimeSpan.FromMinutes(10),ct);
        var file=Path.Combine(directory,"seg000000.vtt");
        if (new FileInfo(file).Length>16*1024*1024) throw new InvalidDataException("Subtitle exceeds limit.");
        var seconds=duration/1000d;
        await File.WriteAllTextAsync(Path.Combine(directory,"index.m3u8"),
            $"#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:{Math.Ceiling(seconds).ToString(CultureInfo.InvariantCulture)}\n#EXT-X-PLAYLIST-TYPE:VOD\n#EXTINF:{seconds.ToString("0.000",CultureInfo.InvariantCulture)},\nseg000000.vtt\n#EXT-X-ENDLIST\n",ct);
    }

    private async Task UploadPlaylistAsync(string directory,string relative,MediaVariant variant,List<string> uploaded,CancellationToken ct,long byteBudget)
    {
        var files = Directory.GetFiles(directory);
        if (!File.Exists(Path.Combine(directory,"index.m3u8")) || files.Length > 20000)
            throw new InvalidDataException("Invalid HLS output.");
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            if (!string.Equals(name, "index.m3u8", StringComparison.Ordinal) && !Regex.IsMatch(name,@"^seg[0-9]{6}\.(ts|vtt)$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)))
                throw new InvalidDataException("Unexpected HLS file.");
            await UploadFileAsync(file,relative+name,variant,uploaded,ct,byteBudget);
        }
    }

    private async Task UploadFileAsync(string file,string relative,MediaVariant variant,List<string> uploaded,CancellationToken ct,long byteBudget)
    {
        var length = new FileInfo(file).Length;
        if (length > byteBudget - variant.SizeBytes) throw new InvalidDataException("Derivative reservation exhausted.");
        var (storage,options)=router.Resolve(variant.StorageLocationCode);
        var key = variant.ObjectPrefix+relative;
        await using var stream = File.OpenRead(file);
        var contentType=relative.EndsWith(".vtt",StringComparison.Ordinal)?"text/vtt":"application/vnd.apple.mpegurl";
        if(relative.EndsWith(".ts",StringComparison.Ordinal))contentType="video/mp2t";
        await storage.PutObjectAsync(new PutObjectRequest { BucketName=options.Bucket,Key=key,InputStream=stream,ContentType=contentType },ct);
        uploaded.Add(key);
        variant.SizeBytes += length;
    }

    private async Task CreateVideoAsync(MediaAsset asset,string input,string dir,MediaVariant variant,List<string> uploaded,IReadOnlyList<MediaTrack>? tracks,MediaTrack[] audioTracks,bool separateAudio,MediaWatermarkPolicy? watermark,string? logoPath,long byteBudget,CancellationToken ct)
    {
        var profiles = HlsRenditionProfile.Select(asset.Width ?? 0, asset.Height ?? 0,
            Math.Min(asset.RequestedMaxHeight??1080,Math.Clamp(config.GetValue("MediaWorker:MaxVideoHeight",1080),360,1080)));
        var master = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-INDEPENDENT-SEGMENTS\n");
        if (separateAudio)
        {
            for(var i=0;i<audioTracks.Length;i++)
            {
                var track=audioTracks[i];
                var folder="a"+Number(i);
                var output=Path.Combine(dir,folder);
                Directory.CreateDirectory(output);
                await EncodeAsync(input,output,null,ct,track.Index);
                await UploadPlaylistAsync(output,folder+"/",variant,uploaded,ct,byteBudget);
                Directory.Delete(output,true);
                Record(variant,track,folder,i==0);
            master.Append(System.Globalization.CultureInfo.InvariantCulture, $"#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio\",NAME=\"Audio {i+1} ({track.Language})\",LANGUAGE=\"{track.Language}\",DEFAULT={(i==0?"YES":"NO")},AUTOSELECT=YES{track.HlsCharacteristics},URI=\"{folder}/index.m3u8\"\n");
            }
        }
        var subtitles=config.GetValue<bool>("MediaWorker:SubtitlesEnabled")?(tracks??[]).Where(x=>string.Equals(x.Kind, "subtitle", StringComparison.Ordinal)).Take(8).ToArray():[];
        for(var i=0;i<subtitles.Length;i++)
        {
            var track=subtitles[i];
            var folder="s"+Number(i);
            var output=Path.Combine(dir,folder);
            Directory.CreateDirectory(output);
            await EncodeSubtitleAsync(input,output,track.Index,asset.DurationMilliseconds??0,ct);
            await UploadPlaylistAsync(output,folder+"/",variant,uploaded,ct,byteBudget);
            Directory.Delete(output,true);
            Record(variant,track,folder,false);
            master.Append(System.Globalization.CultureInfo.InvariantCulture, $"#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"Subtitle {i+1} ({track.Language})\",LANGUAGE=\"{track.Language}\",DEFAULT=NO,AUTOSELECT=YES,FORCED={(track.Forced?"YES":"NO")}{track.HlsCharacteristics},URI=\"{folder}/index.m3u8\"\n");
        }
        foreach (var profile in profiles)
        {
            var folder = "v" + Number(profile.Height);
            var output = Path.Combine(dir,folder);
            Directory.CreateDirectory(output);
            await EncodeAsync(input,output,profile,ct,videoOnly:separateAudio,watermark:watermark,logoPath:logoPath);
            if(watermark?.Enabled==true) File.Delete(Path.Combine(output,"watermark.txt"));
            await UploadPlaylistAsync(output,folder + "/",variant,uploaded,ct,byteBudget);
            Directory.Delete(output,recursive:true);
            master.Append("#EXT-X-STREAM-INF:BANDWIDTH=").Append(Number(profile.Bandwidth))
                .Append(",RESOLUTION=").Append(Number(profile.Width)).Append('x').Append(Number(profile.Height))
                .Append(separateAudio?",AUDIO=\"audio\"":"").Append(subtitles.Length>0?",SUBTITLES=\"subs\"":"")
                .Append('\n').Append(folder).Append("/index.m3u8\n");
        }
        variant.WatermarkRevision = watermark?.Enabled==true?watermark.Revision:null;
        variant.Height = profiles.Max(p => p.Height);
        variant.ManifestName = "master.m3u8";
        var masterFile = Path.Combine(dir,variant.ManifestName);
        await File.WriteAllTextAsync(masterFile,master.ToString(),ct);
        await UploadFileAsync(masterFile,variant.ManifestName,variant,uploaded,ct,byteBudget);
    }

    private async Task CreateSeparateAudioAsync(string input,string dir,MediaVariant variant,List<string> uploaded,MediaTrack[] audioTracks,long byteBudget,CancellationToken ct)
    {
        var master = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n");
        for(var i=0;i<audioTracks.Length;i++)
        {
            var track=audioTracks[i];
            var folder="a"+Number(i);
            var output=Path.Combine(dir,folder);
            Directory.CreateDirectory(output);
            await EncodeAsync(input,output,null,ct,track.Index);
            await UploadPlaylistAsync(output,folder+"/",variant,uploaded,ct,byteBudget);
            Directory.Delete(output,true);
            Record(variant,track,folder,i==0);
            master.Append(System.Globalization.CultureInfo.InvariantCulture, $"#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio\",NAME=\"Audio {i+1} ({track.Language})\",LANGUAGE=\"{track.Language}\",DEFAULT={(i==0?"YES":"NO")},AUTOSELECT=YES{track.HlsCharacteristics},URI=\"{folder}/index.m3u8\"\n");
        }
        master.Append("#EXT-X-STREAM-INF:BANDWIDTH=160000,CODECS=\"mp4a.40.2\",AUDIO=\"audio\"\na0/index.m3u8\n");
        variant.ManifestName="master.m3u8";
        var masterFile=Path.Combine(dir,variant.ManifestName);
        await File.WriteAllTextAsync(masterFile,master.ToString(),ct);
        await UploadFileAsync(masterFile,variant.ManifestName,variant,uploaded,ct,byteBudget);
    }
}
