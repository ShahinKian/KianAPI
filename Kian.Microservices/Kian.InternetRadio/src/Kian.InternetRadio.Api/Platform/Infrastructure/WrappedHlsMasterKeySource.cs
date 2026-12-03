using System.Security.Cryptography;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Local envelope unwrapping. KEKs belong to an externally managed read-only secret mount.
public sealed class WrappedHlsMasterKeySource(IConfiguration config) : IHlsMasterKeySource
{
    private static byte[] ReadExact(string path,int length)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(stream.Length!=length) throw new InvalidDataException("Invalid key envelope size.");
        var bytes=new byte[length];
        try
        {
            stream.ReadExactly(bytes);
            if(stream.ReadByte()!=-1) throw new InvalidDataException("Invalid key envelope size.");
            return bytes;
        }
        catch { CryptographicOperations.ZeroMemory(bytes); throw; }
    }

    private string DirectoryFor(string name)
    {
        var path=config[$"MediaProtection:HlsKeys:{name}"];
        if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("Absolute key directory required.");
        return Path.GetFullPath(path);
    }

    public byte[] Read(string version)
    {
        if(!HlsSessionEncryption.ValidVersion(version)) throw new InvalidOperationException("Invalid HLS key version.");
        var kekVersion=config[$"MediaProtection:HlsKeys:WrappingVersions:{version}"];
        if(!HlsSessionEncryption.ValidVersion(kekVersion)) throw new InvalidOperationException("Wrapping key version unavailable.");
        var envelope=ReadExact(Path.Combine(DirectoryFor("EnvelopeDirectory"),version+".wrapped"),60);
        var kek=ReadExact(Path.Combine(DirectoryFor("WrappingKeyDirectory"),kekVersion+".key"),32);
        var master=new byte[32];
        try
        {
            using var aes=new AesGcm(kek,16);
            var aad=Encoding.UTF8.GetBytes($"kian:hls:master-envelope:v1:{version}:{kekVersion}");
            aes.Decrypt(envelope.AsSpan(0,12),envelope.AsSpan(12,32),envelope.AsSpan(44,16),master,aad);
            return master;
        }
        catch { CryptographicOperations.ZeroMemory(master); throw; }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
}
