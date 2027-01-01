#nullable enable
namespace Kian.InternetRadio.Api.Platform;

// Immutable completed diagnostic snapshot. The root must be a trusted private volume,
// never a public web root. No worker or API accepts paths supplied by a client.
internal static class LiveRenditionSnapshot
{
    internal static string? DirectoryFor(string? root,Guid tenant,Guid channel,Guid publisher,Guid generation)
    {
        if(string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) ||
            tenant==Guid.Empty || channel==Guid.Empty || publisher==Guid.Empty || generation==Guid.Empty)return null;
        return Path.Combine(Path.GetFullPath(root),tenant.ToString("N"),channel.ToString("N"),publisher.ToString("N"),generation.ToString("N"));
    }

    internal static bool ValidResource(string resource)=>!string.IsNullOrEmpty(resource) && !resource.Any(char.IsControl) &&
        string.Equals(Path.GetFileName(resource),resource,StringComparison.Ordinal) &&
        (string.Equals(resource, "master.m3u8", StringComparison.Ordinal) || LiveRenditionOutput.ValidResource(resource));

    // Every existing component of the trusted volume path must be a real directory, not a link.
    internal static bool SafeDirectory(string path)
    {
        for(DirectoryInfo? directory=new(path);directory is not null;directory=directory.Parent)
            if(!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
        return true;
    }

    internal static string? Provision(string? root,Guid tenant,Guid channel,Guid publisher,Guid generation)
    {
        var target=DirectoryFor(root,tenant,channel,publisher,generation);
        if(target is null || !SafeDirectory(Path.GetFullPath(root!)))return null;
        var current=Path.GetFullPath(root!);
        foreach(var id in new[]{tenant,channel,publisher})
        {
            current=Path.Combine(current,id.ToString("N"));
            Directory.CreateDirectory(current);
            if(!SafeDirectory(current))return null;
        }
        return target;
    }

    // Only delete a known generation, never recursively walk arbitrary operator paths.
    internal static bool DeleteGeneration(string? root,Guid tenant,Guid channel,Guid publisher,Guid generation)
    {
        var path=DirectoryFor(root,tenant,channel,publisher,generation);
        if(path is null)return false;
        var fullRoot=Path.GetFullPath(root!);
        var expected=Path.Combine(tenant.ToString("N"),channel.ToString("N"),publisher.ToString("N"),generation.ToString("N"));
        // Refuse anything except the exact four GUID components under the configured root.
        if(!string.Equals(Path.GetRelativePath(fullRoot,path),expected,StringComparison.Ordinal) || !SafeDirectory(fullRoot))return false;
        if(!Directory.Exists(path))return true;
        if(!SafeDirectory(path))return false;
        var entries=new DirectoryInfo(path).EnumerateFileSystemInfos().Take(41).ToArray();
        if(entries.Length>40 || entries.Any(x=>x is not FileInfo || x.Attributes.HasFlag(FileAttributes.ReparsePoint) || !ValidResource(x.Name)))return false;
        foreach(var entry in entries)entry.Delete();
        if(!SafeDirectory(path))return false;
        // SCS follows database GUIDs but cannot infer the exact relative-path check, the
        // trusted private root, and the reparse-point/allowlist checks above. Never recurse.
#pragma warning disable SCS0018
        Directory.Delete(path,false);
#pragma warning restore SCS0018
        return true;
    }

    internal static async Task<byte[]?> ReadAsync(string directory,string resource,CancellationToken ct)
    {
        if(!ValidResource(resource) || !Path.IsPathFullyQualified(directory))return null;
        var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if(!SafeDirectory(root))return null;
        var path=Path.GetFullPath(Path.Combine(root,resource));
        if(!string.Equals(Path.GetDirectoryName(path),root,StringComparison.Ordinal) ||
            !string.Equals(Path.GetFileName(path),resource,StringComparison.Ordinal))return null;
        // The directory is server-derived, checked for links, and resource is an allowlisted basename.
        // SCS cannot model these validation helpers or canonical GUID path components.
#pragma warning disable SCS0018
        var file=new FileInfo(path);
#pragma warning restore SCS0018
        if(!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))return null;
        var limit=resource.EndsWith(".m3u8",StringComparison.Ordinal)?32768:2*1024*1024;
        if(file.Length<=0 || file.Length>limit)return null;
        // Same validated path; retain rejection of symlinks and bounded file reads.
#pragma warning disable SCS0018
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,16384,true);
#pragma warning restore SCS0018
        if(stream.Length<=0 || stream.Length>limit)return null;
        var bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes,ct);
        return bytes;
    }

    // Publish only inside the operator-configured private root. All directory components
    // below it are canonical GUIDs, never arbitrary database or client-supplied paths.
    internal static async Task<bool> PublishAsync(LiveRenditionOutput output,string root,Guid tenant,Guid channel,
        Guid publisher,Guid generation,bool rolling,CancellationToken ct,bool video=false)
    {
        if(!output.Validate(rolling,video))return false;
        var target=DirectoryFor(root,tenant,channel,publisher,generation);
        if(target is null)return false;
        var fullRoot=Path.GetFullPath(root);
        var expected=Path.Combine(tenant.ToString("N"),channel.ToString("N"),publisher.ToString("N"),generation.ToString("N"));
        if(!string.Equals(Path.GetRelativePath(fullRoot,target),expected,StringComparison.Ordinal) || !SafeDirectory(fullRoot))return false;
        var parent=Path.GetDirectoryName(target);
        if(parent is null || !SafeDirectory(parent) || Directory.Exists(target) || File.Exists(target))return false;
        var staging=Path.Combine(parent,".stage-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(staging) || File.Exists(staging))return false;
        if(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            Directory.CreateDirectory(staging,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else Directory.CreateDirectory(staging);
        try
        {
            if(!SafeDirectory(staging))return false;
            if(!await CopyResourcesAsync(output,staging,video,ct))return false;
            if(!SafeDirectory(staging) || !SafeDirectory(parent) || Directory.Exists(target) || File.Exists(target))return false;
            // Atomic move between siblings under the validated private parent; never overwrite.
#pragma warning disable SCS0018
            Directory.Move(staging,target);
#pragma warning restore SCS0018
            return true;
        }
        finally
        {
            if(Directory.Exists(staging) && SafeDirectory(staging))
            {
                // Never recursively delete a directory. Unexpected files or links are left for review.
                var entries=new DirectoryInfo(staging).EnumerateFileSystemInfos().Take(41).ToArray();
                if(entries.Length<=40 && entries.All(x=>x is FileInfo && !x.Attributes.HasFlag(FileAttributes.ReparsePoint) && ValidResource(x.Name) && !x.Name.Any(char.IsControl)))
                {
                    foreach(var entry in entries)entry.Delete();
                    // Staging is a server-generated GUID sibling in the verified private directory.
#pragma warning disable SCS0018
                    Directory.Delete(staging,false);
#pragma warning restore SCS0018
                }
            }
        }
    }
    private static async Task<bool> CopyResourcesAsync(LiveRenditionOutput output,string staging,bool video,CancellationToken ct)
    {
        foreach(var name in output.ReferencedResources(video))
        {
            ct.ThrowIfCancellationRequested();
            if(!ValidResource(name) || name.Any(char.IsControl) || !string.Equals(Path.GetFileName(name),name,StringComparison.Ordinal))return false;
            var destination=Path.GetFullPath(Path.Combine(staging,name));
            if(!string.Equals(Path.GetDirectoryName(destination),staging,StringComparison.Ordinal) || !SafeDirectory(staging))return false;
            var bytes=await ReadAsync(output.DirectoryPath,name,ct);
            if(bytes is null || !SafeDirectory(staging))return false;
            // SCS cannot infer the canonical GUID root, allowlisted basename and link checks above.
#pragma warning disable SCS0018
            await using var stream=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None,16384,true);
#pragma warning restore SCS0018
            await stream.WriteAsync(bytes.AsMemory(),ct);
        }
        return true;
    }
}
