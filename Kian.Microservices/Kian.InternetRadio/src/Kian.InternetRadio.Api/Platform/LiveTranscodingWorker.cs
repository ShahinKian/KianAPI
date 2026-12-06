#nullable enable
using System.Globalization;
using Kian.InternetRadio.Api.Platform.Infrastructure;

namespace Kian.InternetRadio.Api.Platform;

// Process-local weighted admission. The worker must be hosted in a resource-limited container.
// No HTTP endpoint can start this worker; orchestration and lease fencing are separate concerns.
internal sealed class LiveTranscodingWorker(int maximumUnits,int maximumTenantUnits)
{
    private readonly object gate=new();
    private readonly Dictionary<Guid,int> tenants=new();
    private int used;

    internal static int Cost(IReadOnlyList<LiveTranscodingProfiles.Profile> profiles)
    {
        if(profiles.Count is <1 or >4)throw new ArgumentException("Invalid ladder.");
        return profiles.Sum(p=>p.Width is int w && p.Height is int h?
            checked((int)Math.Max(1,((long)w*h+230399)/230400)):1);
    }

    internal IDisposable? TryReserve(Guid tenant,int units)
    {
        if(tenant==Guid.Empty || units<=0 || maximumUnits<=0 || maximumTenantUnits<=0)return null;
        lock(gate)
        {
            var current=tenants.GetValueOrDefault(tenant);
            if(units>maximumUnits-used || units>maximumTenantUnits-current)return null;
            tenants[tenant]=current+units;used+=units;
            return new Reservation(this,tenant,units);
        }
    }

    private sealed class Reservation(LiveTranscodingWorker owner,Guid tenant,int units):IDisposable
    {
        private int released;
        public void Dispose()
        {
            if(Interlocked.Exchange(ref released,1)!=0)return;
            lock(owner.gate)
            {
                owner.used-=units;
                var remaining=owner.tenants[tenant]-units;
                if(remaining==0)owner.tenants.Remove(tenant);
                else owner.tenants[tenant]=remaining;
            }
        }
    }

    // Only a private local RTMP relay, never a caller-supplied host or command.
    internal static IReadOnlyList<string> Arguments(Guid tenant,Guid channel,Guid source,
        LiveTranscodingProfiles.Profile profile)
    {
        if(tenant==Guid.Empty || channel==Guid.Empty || source==Guid.Empty)
            throw new ArgumentException("Invalid source scope.");
        var video=profile.Width.HasValue;
        if(profile.AudioKbps is <64 or >192 ||
            (video && (profile.Width is <2 or >1920 || profile.Height is null or <2 or >1080 ||
            profile.Width%2!=0 || profile.Height%2!=0 || profile.VideoKbps is <400 or >4000 || profile.FramesPerSecond!=30)) ||
            (!video && (profile.Height.HasValue || profile.FramesPerSecond.HasValue || profile.VideoKbps!=0)))
            throw new ArgumentException("Invalid rendition.");
        static string N(int n)=>n.ToString(CultureInfo.InvariantCulture);
        var args=new List<string>{"-nostdin","-v","error","-protocol_whitelist","rtmp,tcp",
            "-rw_timeout","5000000","-i",$"rtmp://127.0.0.1:1935/live/{tenant:N}/{channel:N}/{source:N}",
            "-map_metadata","-1","-map_chapters","-1","-threads","2","-filter_threads","1"};
        if(video)
        {
            args.AddRange(["-map","0:v:0","-vf",$"scale={N(profile.Width!.Value)}:{N(profile.Height!.Value)},setsar=1,fps=30",
                "-c:v","libx264","-preset","veryfast","-pix_fmt","yuv420p","-b:v",N(profile.VideoKbps)+"k",
                "-maxrate",N(profile.VideoKbps)+"k","-bufsize",N(profile.VideoKbps*2)+"k",
                "-g","60","-keyint_min","60","-sc_threshold","0","-flags","+cgop"]);
        }
        else args.Add("-vn");
        args.AddRange(["-map","0:a:0","-c:a","aac","-b:a",N(profile.AudioKbps)+"k","-f","null","-"]);
        return args;
    }

    // Run only under an existing short-lived distributed reservation, and stop on loss of readiness.
    // Probe output is discarded; a future publisher must implement destination fencing separately.
    internal async Task RunReservedProbeAsync(LiveTranscodingAdmission admission,Guid tenant,Guid channel,Guid publisher,
        Guid lease,Guid worker,Guid source,LiveTranscodingProfiles.Profile profile,string directory,CancellationToken ct)
    {
        if(!await admission.IsCurrentAsync(tenant,channel,publisher,lease,worker,ct,source))
            throw new InvalidOperationException("Live encoder reservation is not current.");
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromSeconds(8));
        var task=ProbeAsync(tenant,channel,source,profile,directory,stop.Token);
        try
        {
            while(!task.IsCompleted)
            {
                await Task.WhenAny(task,Task.Delay(500,stop.Token));
                if(task.IsCompleted)break;
                if(stop.IsCancellationRequested || !await admission.IsCurrentAsync(tenant,channel,publisher,lease,worker,stop.Token,source))
                    break;
            }
        }
        finally
        {
            await stop.CancelAsync();
            try{await task;}catch(OperationCanceledException) when(stop.IsCancellationRequested){}
            finally
            {
                using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await admission.ReleaseAsync(tenant,lease,worker,cleanup.Token);
            }
        }
    }

    // Bounded encoder probe only: discards output. Caller must supply a lease-linked cancellation token.
    internal async Task<bool> ProbeAsync(Guid tenant,Guid channel,Guid source,
        LiveTranscodingProfiles.Profile profile,string workingDirectory,CancellationToken ct)
    {
        var args=Arguments(tenant,channel,source,profile);
        using var reservation=TryReserve(tenant,Cost([profile]));
        if(reservation is null)return false;
        await MediaProcessRunner.RunAsync("ffmpeg",args,workingDirectory,TimeSpan.FromSeconds(15),ct);
        return true;
    }
}
