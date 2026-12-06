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

    internal static bool ValidResource(string resource)=>resource=="master.m3u8" || LiveRenditionOutput.ValidResource(resource);

    // Every existing component of the trusted volume path must be a real directory, not a link.
    private static bool SafeDirectory(string path)
    {
        for(DirectoryInfo? directory=new(path);directory is not null;directory=directory.Parent)
            if(!directory.Exists || (directory.Attributes&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }

    internal static async Task<byte[]?> ReadAsync(string directory,string resource,CancellationToken ct)
    {
        if(!ValidResource(resource) || !SafeDirectory(directory))return null;
        var file=new FileInfo(Path.Combine(directory,resource));
        if(!file.Exists || (file.Attributes&FileAttributes.ReparsePoint)!=0)return null;
        var limit=resource.EndsWith(".m3u8",StringComparison.Ordinal)?32768:2*1024*1024;
        if(file.Length<=0 || file.Length>limit)return null;
        await using var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,16384,true);
        if(stream.Length<=0 || stream.Length>limit)return null;
        var bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes,ct);
        return bytes;
    }

    // Only closed, validated graphs can be copied. Publish atomically using a sibling staging directory.
    // The calling operator must provide a private, already provisioned parent directory.
    internal static async Task<bool> PublishAsync(LiveRenditionOutput output,string target,bool rolling,CancellationToken ct)
    {
        if(!output.Validate(rolling))return false;
        var parent=Path.GetDirectoryName(target);
        if(parent is null || !SafeDirectory(parent) || Directory.Exists(target))return false;
        var staging=Path.Combine(parent,".stage-"+Guid.NewGuid().ToString("N"));
        if(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            Directory.CreateDirectory(staging,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else Directory.CreateDirectory(staging);
        try
        {
            foreach(var name in output.ReferencedResources())
            {
                ct.ThrowIfCancellationRequested();
                var bytes=await ReadAsync(output.DirectoryPath,name,ct);
                if(bytes is null)return false;
                await File.WriteAllBytesAsync(Path.Combine(staging,name),bytes,ct);
            }
            Directory.Move(staging,target);
            return true;
        }
        finally
        {
            if(Directory.Exists(staging))Directory.Delete(staging,true);
        }
    }
}
