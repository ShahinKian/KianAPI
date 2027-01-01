#nullable enable
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform;

// Private, disposable output of a bounded audio HLS probe. No client-facing URL is issued.
internal sealed partial class LiveRenditionOutput : IDisposable
{
    internal string DirectoryPath {get;}
    private LiveRenditionOutput(string directory)=>DirectoryPath=directory;

    internal static LiveRenditionOutput Create(Guid lease)
    {
        if(lease==Guid.Empty)throw new ArgumentException("Invalid output lease.", nameof(lease));
        var directory=Path.Combine(Path.GetTempPath(),"kian-live-"+lease.ToString("N")+"-"+Guid.NewGuid().ToString("N"));
        if(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            Directory.CreateDirectory(directory,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else Directory.CreateDirectory(directory);
        return new LiveRenditionOutput(directory);
    }

    [GeneratedRegex(@"^[av][01]_(?:index\.m3u8|seg[0-9]{6}\.ts)$",RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Resource();

    internal static bool ValidResource(string name)=>Resource().IsMatch(name);

    internal IEnumerable<string> ReferencedResources(bool video=false)
    {
        yield return "master.m3u8";
        for(var i=0;i<2;i++)
        {
            var name=$"{(video?"v":"a")}{i}_index.m3u8";
            yield return name;
            foreach(var segment in File.ReadAllLines(Path.Combine(DirectoryPath,name)).Select(x=>x.Trim()).Where(x=>x.Length>0 && !x.StartsWith('#')))
                yield return segment;
        }
    }

    internal static IReadOnlyList<string> Arguments(Guid tenant,Guid channel,Guid source,Guid lease,Guid worker,string secret,bool rolling=false,bool capture=false)
    {
        if(tenant==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(tenant));
        if(channel==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(channel));
        if(source==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(source));
        if(lease==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(lease));
        if(worker==Guid.Empty)throw new ArgumentException("Invalid encoder scope.", nameof(worker));
        if(secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Invalid encoder scope.", nameof(secret));
        var args=new List<string>{"-nostdin","-v","error","-protocol_whitelist","rtmp,tcp","-rw_timeout","5000000",
            "-i",$"rtmp://127.0.0.1:1935/live/{tenant:N}/{channel:N}/{source:N}?user=kian-transcoder-{lease:N}-{worker:N}&pass={secret}",
            "-map_metadata","-1","-map_chapters","-1","-vn","-map","0:a:0","-map","0:a:0",
            "-c:a","aac","-b:a:0","64k","-b:a:1","128k","-threads:a","1","-t","5",
            "-f","hls","-hls_time","1","-hls_list_size","6","-hls_flags","temp_file+independent_segments",
            "-master_pl_name","master.m3u8","-var_stream_map","a:0 a:1",
            "-hls_segment_filename","a%v_seg%06d.ts","a%v_index.m3u8"};
        if(capture && rolling)throw new ArgumentException("Capture cannot use rolling deletion.", nameof(rolling));
        if(capture)
        {
            args[args.IndexOf("-t")+1]="12";
            args[args.IndexOf("-hls_time")+1]="2";
        }
        if(rolling)
        {
            args[args.IndexOf("-t")+1]="12";
            args[args.IndexOf("-hls_list_size")+1]="3";
            args[args.IndexOf("-hls_flags")+1]="temp_file+independent_segments+delete_segments";
            args.InsertRange(args.IndexOf("-master_pl_name"),["-hls_delete_threshold","1"]);
        }
        return args;
    }

    internal bool WithinBudget()
    {
        long total=0;var count=0;
        foreach(var entry in new DirectoryInfo(DirectoryPath).EnumerateFileSystemInfos())
        {
            if(entry is not FileInfo file || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
            if(++count>40 || file.Length>2*1024*1024)return false;
            total+=file.Length;
            if(total>8*1024*1024)return false;
        }
        return true;
    }

    internal bool Validate(bool rolling=false,bool video=false)
    {
        if(video && rolling)return false;
        if(!WithinBudget())return false;
        var files=new DirectoryInfo(DirectoryPath).GetFiles();
        if(files.Any(x=>!string.Equals(x.Name, "master.m3u8", StringComparison.Ordinal) && !Resource().IsMatch(x.Name)))return false;
        var master=Path.Combine(DirectoryPath,"master.m3u8");
        if(!File.Exists(master) || new FileInfo(master).Length>32768)return false;
        var masterText=File.ReadAllText(master);
        if(LiveHlsEndpoints.Rewrite(masterText) is null)return false;
        var children=masterText.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0 && !x.StartsWith('#')).ToArray();
        if(children.Length!=2 || !children.ToHashSet(StringComparer.Ordinal).SetEquals(video?new[]{"v0_index.m3u8","v1_index.m3u8"}:new[]{"a0_index.m3u8","a1_index.m3u8"}))return false;
        var expected=new HashSet<string>(StringComparer.Ordinal){"master.m3u8"};
        if(!ValidateRenditions(expected,rolling,video))return false;
        if(!rolling)return expected.SetEquals(files.Select(x=>x.Name));
        // Only one retired segment per rendition may remain after the rolling window closes.
        for(var i=0;i<2;i++)
        {
            var prefix=$"a{i}_seg";
            var retired=files.Where(x=>!expected.Contains(x.Name) && x.Name.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            if(retired.Length>1)return false;
            var first=expected.Where(x=>x.StartsWith(prefix,StringComparison.Ordinal)).OrderBy(x=>x,StringComparer.Ordinal).First();
            if(retired.Any(x=>string.CompareOrdinal(x.Name,first)>=0))return false;
        }
        return files.All(x=>expected.Contains(x.Name) || x.Name.StartsWith("a0_seg",StringComparison.Ordinal) || x.Name.StartsWith("a1_seg",StringComparison.Ordinal));
    }

    public void Dispose()=>Directory.Delete(DirectoryPath,true);

    private bool ValidateRenditions(HashSet<string> expected,bool rolling,bool video)
    {
        for(var i=0;i<2;i++)
        {
            var name=$"{(video?"v":"a")}{i}_index.m3u8";expected.Add(name);
            var path=Path.Combine(DirectoryPath,name);
            if(!File.Exists(path) || new FileInfo(path).Length>32768)return false;
            var text=File.ReadAllText(path);
            if(LiveHlsEndpoints.Rewrite(text) is null || !text.Contains("#EXT-X-ENDLIST",StringComparison.Ordinal))return false;
            var segments=text.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0 && !x.StartsWith('#')).ToArray();
            if(segments.Length is <3 or >6 || rolling && segments.Length!=3)return false;
            foreach(var segment in segments)
            {
                if(!Resource().IsMatch(segment) || !segment.StartsWith($"{(video?"v":"a")}{i}_seg",StringComparison.Ordinal) ||
                    !segment.EndsWith(".ts",StringComparison.Ordinal) || !expected.Add(segment))return false;
                var file=new FileInfo(Path.Combine(DirectoryPath,segment));
                if(!file.Exists || file.Length==0)return false;
            }
        }
        return true;
    }
}
