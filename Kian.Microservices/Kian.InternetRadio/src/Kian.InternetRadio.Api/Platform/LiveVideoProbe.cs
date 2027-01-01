#nullable enable
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Kian.InternetRadio.Api.Platform;

// Bounded diagnostic source inspection, never accept a caller-controlled URL or executable.
internal static class LiveVideoProbe
{
    internal const int MaximumUnits=5;
    internal static string Input(Guid tenant,Guid channel,Guid source,Guid lease,Guid worker,string secret)
    {
        if(tenant==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(tenant));
        if(channel==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(channel));
        if(source==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(source));
        if(lease==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(lease));
        if(worker==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(worker));
        if(secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit))throw new ArgumentException("Invalid encoder scope.", nameof(secret));
        return $"rtmp://127.0.0.1:1935/live/{tenant:N}/{channel:N}/{source:N}?user=kian-transcoder-{lease:N}-{worker:N}&pass={secret}";
    }

    internal static IReadOnlyList<LiveTranscodingProfiles.Profile> Parse(string json)
    {
        if(json.Length>16384)return [];
        try
        {
            using var doc=JsonDocument.Parse(json);
            if(!doc.RootElement.TryGetProperty("streams",out var streams) || streams.ValueKind!=JsonValueKind.Array)return [];
            var video=streams.EnumerateArray().Where(x=>x.TryGetProperty("codec_type",out var kind) && string.Equals(kind.GetString(), "video", StringComparison.Ordinal)).ToArray();
            if(video.Length!=1 || !streams.EnumerateArray().Any(x=>x.TryGetProperty("codec_type",out var kind) && string.Equals(kind.GetString(), "audio", StringComparison.Ordinal)))return [];
            if(!video[0].TryGetProperty("width",out var w) || !video[0].TryGetProperty("height",out var h) ||
                !w.TryGetInt32(out var width) || !h.TryGetInt32(out var height) ||
                width is <2 or >1920 || height is <480 or >1080)return [];
            var profiles=LiveTranscodingProfiles.Select("Video",width,height,480,2);
            return profiles.Count==2 && LiveTranscodingWorker.Cost(profiles)<=MaximumUnits?profiles:[];
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or ArgumentException or OverflowException){return [];}
    }

    internal static async Task<IReadOnlyList<LiveTranscodingProfiles.Profile>> InspectAsync(Guid tenant,Guid channel,Guid source,
        Guid lease,Guid worker,string secret,CancellationToken ct)
    {
        var info=new ProcessStartInfo("ffprobe"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        foreach(var arg in new[]{"-v","error","-protocol_whitelist","rtmp,tcp","-rw_timeout","3000000",
            "-analyzeduration","1000000","-probesize","262144","-show_entries","stream=codec_type,width,height","-of","json",
            Input(tenant,channel,source,lease,worker,secret)})info.ArgumentList.Add(arg);
        using var process=Process.Start(info)??throw new InvalidOperationException("Video probe unavailable.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var errors=process.StandardError.BaseStream.CopyToAsync(Stream.Null,timeout.Token);
            var buffer=new char[4096];var text=new System.Text.StringBuilder();
            int read;
            while((read=await process.StandardOutput.ReadAsync(buffer.AsMemory(),timeout.Token))!=0)
            {
                if(text.Length+read>16384)throw new InvalidDataException("Video probe output too large.");
                text.Append(buffer,0,read);
            }
            await process.WaitForExitAsync(timeout.Token);await errors;
            return process.ExitCode==0?Parse(text.ToString()):[];
        }
        finally
        {
            if(!process.HasExited){process.Kill(entireProcessTree:true);await process.WaitForExitAsync(CancellationToken.None);}
        }
    }

    internal static IReadOnlyList<string> Arguments(Guid tenant,Guid channel,Guid source,Guid lease,Guid worker,string secret,
        IReadOnlyList<LiveTranscodingProfiles.Profile> profiles,bool capture=false)
    {
        if(profiles.Count!=2 || LiveTranscodingWorker.Cost(profiles)>MaximumUnits ||
            profiles.Any(p=>p.Width is null or <2 or >1920 || p.Height is null or <2 or >480 ||
                p.Width%2!=0 || p.Height%2!=0 || p.VideoKbps is <400 or >1000 || p.AudioKbps!=128 || p.FramesPerSecond!=30))
            throw new ArgumentException("Invalid diagnostic video ladder.", nameof(profiles));
        static string N(int n)=>n.ToString(CultureInfo.InvariantCulture);
        var graph=$"[0:v]split=2[x0][x1];[x0]scale={N(profiles[0].Width!.Value)}:{N(profiles[0].Height!.Value)},setsar=1,fps=30[v0];[x1]scale={N(profiles[1].Width!.Value)}:{N(profiles[1].Height!.Value)},setsar=1,fps=30[v1]";
        return ["-nostdin","-v","error","-protocol_whitelist","rtmp,tcp","-rw_timeout","5000000",
            "-i",Input(tenant,channel,source,lease,worker,secret),"-map_metadata","-1","-map_chapters","-1",
            "-filter_complex_threads","1","-filter_complex",graph,"-map","[v0]","-map","0:a:0","-map","[v1]","-map","0:a:0",
            "-c:v","libx264","-preset","ultrafast","-threads:v","2","-pix_fmt","yuv420p",
            "-b:v:0",N(profiles[0].VideoKbps)+"k","-b:v:1",N(profiles[1].VideoKbps)+"k",
            "-g","60","-keyint_min","60","-sc_threshold","0","-flags","+cgop",
            "-c:a","aac","-b:a","128k","-threads:a","1","-t",capture?"12":"6","-f","hls","-hls_time","2","-hls_list_size","6",
            "-hls_flags","temp_file+independent_segments","-master_pl_name","master.m3u8",
            "-var_stream_map","v:0,a:0 v:1,a:1","-hls_segment_filename","v%v_seg%06d.ts","v%v_index.m3u8"];
    }
}
