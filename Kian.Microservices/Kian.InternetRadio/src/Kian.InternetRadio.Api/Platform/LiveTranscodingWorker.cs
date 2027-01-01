#nullable enable
using System.Globalization;
using System.Diagnostics;
using Kian.InternetRadio.Api.Platform.Infrastructure;

namespace Kian.InternetRadio.Api.Platform;

// Process-local weighted admission. The worker must be hosted in a resource-limited container.
// No HTTP endpoint can start this worker; orchestration and lease fencing are separate concerns.
internal sealed class LiveTranscodingWorker(int maximumUnits,int maximumTenantUnits)
{
    private readonly System.Threading.Lock gate=new();
    private readonly Dictionary<Guid,int> tenants=new();
    private int used;

    internal static int Cost(IReadOnlyList<LiveTranscodingProfiles.Profile> profiles)
    {
        if(profiles.Count is <1 or >4)throw new ArgumentException("Invalid ladder.", nameof(profiles));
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
        if(tenant==Guid.Empty)throw new ArgumentException("Invalid source scope.", nameof(tenant));
        if(channel==Guid.Empty)throw new ArgumentException("Invalid source scope.", nameof(channel));
        if(source==Guid.Empty)throw new ArgumentException("Invalid source scope.", nameof(source));
        var video=profile.Width.HasValue;
        if(profile.AudioKbps is <64 or >192 ||
            (video && (profile.Width is <2 or >1920 || profile.Height is null or <2 or >1080 ||
            profile.Width%2!=0 || profile.Height%2!=0 || profile.VideoKbps is <400 or >4000 || profile.FramesPerSecond!=30)) ||
            (!video && (profile.Height.HasValue || profile.FramesPerSecond.HasValue || profile.VideoKbps!=0)))
            throw new ArgumentException("Invalid rendition.", nameof(profile));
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
        Guid lease,Guid worker,Guid source,LiveTranscodingProfiles.Profile profile,string directory,CancellationToken ct,string? relaySecret=null,bool outputProbe=false,bool rollingProbe=false,string? snapshotRoot=null,bool videoProbe=false,bool capture=false)
    {
        var reason="Failed";
        var elapsed=Stopwatch.StartNew();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Keep this pilot bounded even when reservations can renew.
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        Task<bool>? task=null;
        using var watchdog=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        try
        {
            if(!await RenewWatchdogAsync(admission,tenant,channel,publisher,lease,worker,source,watchdog,stop.Token,rollingProbe||videoProbe||capture?25:10)){reason="LeaseLost";return;}
            task=outputProbe
                ? OutputProbeAsync(tenant,channel,source,lease,worker,relaySecret!,watchdog.Token,rollingProbe,snapshotRoot,publisher,videoProbe,capture)
                : ProbeAsync(tenant,channel,source,profile,directory,watchdog.Token,relaySecret,lease,worker);
            var timer=Stopwatch.StartNew();
            while(!task.IsCompleted)
            {
                await Task.WhenAny(task,Task.Delay(500,watchdog.Token));
                if(task.IsCompleted)break;
                if(watchdog.IsCancellationRequested){reason="Cancelled";break;}
                if(!await CheckProbeLeaseAsync(admission,tenant,channel,publisher,lease,worker,source,watchdog,timer,rollingProbe||videoProbe?25:10))
                {reason="LeaseLost";break;}
            }
            if(task.IsCompletedSuccessfully && !string.Equals(reason, "LeaseLost", StringComparison.Ordinal) && !watchdog.IsCancellationRequested)
                reason=await task && await admission.IsCurrentAsync(tenant,channel,publisher,lease,worker,stop.Token,source)?"Completed":"Failed";
            else if(task.IsFaulted)await task;
            else if(task.IsCanceled)reason="Cancelled";
        }
        catch(OperationCanceledException){reason="Cancelled";throw;}
        finally
        {
            await stop.CancelAsync();
            try{if(task is not null)await task;}
            catch(OperationCanceledException) when(stop.IsCancellationRequested){ /* Cancellation is expected on this shutdown/timeout path. */ }
            finally
            {
                await ReleaseProbeAsync(admission,tenant,lease,worker,reason,elapsed);
            }
        }
    }

    private static async Task<bool> CheckProbeLeaseAsync(LiveTranscodingAdmission admission,Guid tenant,Guid channel,Guid publisher,Guid lease,Guid worker,Guid source,CancellationTokenSource watchdog,Stopwatch timer,int windowSeconds)
    {
        if(!await admission.IsCurrentAsync(tenant,channel,publisher,lease,worker,watchdog.Token,source))return false;
        if(timer.Elapsed>=TimeSpan.FromSeconds(2))
        {
            if(!await RenewWatchdogAsync(admission,tenant,channel,publisher,lease,worker,source,watchdog,watchdog.Token,windowSeconds))return false;
            timer.Restart();
        }
        return true;
    }

    private static async Task<bool> RenewWatchdogAsync(LiveTranscodingAdmission admission,Guid tenant,Guid channel,Guid publisher,Guid lease,Guid worker,Guid source,CancellationTokenSource watchdog,CancellationToken ct,int windowSeconds)
    {
        var deadline=await admission.RenewAsync(tenant,channel,publisher,lease,worker,source,ct,windowSeconds);
        return TrySetWatchdog(watchdog,deadline);
    }

    private static bool TrySetWatchdog(CancellationTokenSource watchdog,DateTimeOffset? deadline)
    {
        if(deadline is null)return false;
        var remaining=deadline.Value-DateTimeOffset.UtcNow;
        if(remaining<=TimeSpan.FromSeconds(1))return false;
        watchdog.CancelAfter(remaining<TimeSpan.FromSeconds(6)?remaining-TimeSpan.FromMilliseconds(500):TimeSpan.FromSeconds(6));
        return true;
    }

    private async Task<bool> OutputProbeAsync(Guid tenant,Guid channel,Guid source,Guid lease,Guid worker,string secret,CancellationToken ct,bool rolling,string? snapshotRoot,Guid publisher,bool video,bool capture)
    {
        using var reservation=TryReserve(tenant,video?LiveVideoProbe.MaximumUnits:2);
        if(reservation is null)return false;
        var profiles=video?await LiveVideoProbe.InspectAsync(tenant,channel,source,lease,worker,secret,ct):null;
        if(video && profiles?.Count!=2)return false;
        var args=video?LiveVideoProbe.Arguments(tenant,channel,source,lease,worker,secret,profiles!,capture):LiveRenditionOutput.Arguments(tenant,channel,source,lease,worker,secret,rolling,capture);
        using var output=LiveRenditionOutput.Create(lease);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var task=MediaProcessRunner.RunAsync("ffmpeg",args,output.DirectoryPath,TimeSpan.FromSeconds(rolling||capture?18:15),stop.Token);
        try
        {
            while(!task.IsCompleted)
            {
                await Task.WhenAny(task,Task.Delay(250,stop.Token));
                if(!output.WithinBudget())throw new InvalidDataException("Live diagnostic output exceeds budget.");
                stop.Token.ThrowIfCancellationRequested();
            }
            await task;
            if(!output.Validate(rolling,video))return false;
            if(snapshotRoot is null)return true;
            var target=LiveRenditionSnapshot.Provision(snapshotRoot,tenant,channel,publisher,lease);
            return target is not null && await LiveRenditionSnapshot.PublishAsync(output,snapshotRoot,tenant,channel,publisher,lease,rolling,stop.Token,video);
        }
        finally
        {
            await stop.CancelAsync();
            try{await task;}catch(OperationCanceledException) when(stop.IsCancellationRequested){ /* Cancellation is expected on this shutdown/timeout path. */ }
        }
    }

    // Bounded encoder probe only: discards output. Caller must supply a lease-linked cancellation token.
    internal async Task<bool> ProbeAsync(Guid tenant,Guid channel,Guid source,
        LiveTranscodingProfiles.Profile profile,string workingDirectory,CancellationToken ct,string? relaySecret=null,Guid? lease=null,Guid? worker=null)
    {
        var args=Arguments(tenant,channel,source,profile).ToList();
        if(relaySecret is not null)
        {
            if(relaySecret.Length!=64 || !relaySecret.All(char.IsAsciiHexDigit) || lease is null || worker is null ||
                lease==Guid.Empty || worker==Guid.Empty)
                throw new ArgumentException("Invalid relay credentials.", nameof(relaySecret));
            var input=args.IndexOf("-i")+1;
            args[input]+=$"?user=kian-transcoder-{lease.Value:N}-{worker.Value:N}&pass={relaySecret}";
        }
        // A successful bounded probe must exit normally rather than hit the process timeout.
        args.InsertRange(args.Count-3,["-t","5"]);
        using var reservation=TryReserve(tenant,Cost([profile]));
        if(reservation is null)return false;
        await MediaProcessRunner.RunAsync("ffmpeg",args,workingDirectory,TimeSpan.FromSeconds(15),ct);
        return true;
    }

    private static async Task ReleaseProbeAsync(LiveTranscodingAdmission admission,Guid tenant,Guid lease,Guid worker,string reason,Stopwatch elapsed)
    {
        using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var released=await admission.ReleaseAsync(tenant,lease,worker,cleanup.Token,reason);
        LivePlatformMetrics.ProbeEnded(released?reason:"Unconfirmed",elapsed.Elapsed.TotalMilliseconds);
    }
}
