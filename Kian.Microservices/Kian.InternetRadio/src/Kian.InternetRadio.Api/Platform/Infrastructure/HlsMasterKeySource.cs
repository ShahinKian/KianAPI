using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public interface IHlsMasterKeySource
{
    // Caller owns the returned buffer and must zero it after use.
    byte[] Read(string version);
}

public sealed class HlsMasterKeySource(IConfiguration config) : IHlsMasterKeySource
{
    public byte[] Read(string version)
    {
        if(!HlsSessionEncryption.ValidVersion(version)) throw new InvalidOperationException("Invalid key version.");
        var mode=config["MediaProtection:HlsKeys:Source"]??"Configuration";
        byte[] material;
        if(string.Equals(mode, "Configuration", StringComparison.Ordinal))
        {
            var encoded=config[$"MediaProtection:HlsKeys:Versions:{version}"]
                ??throw new InvalidOperationException("HLS key unavailable.");
            material=Convert.FromBase64String(encoded);
        }
        else if(string.Equals(mode, "MountedSecret", StringComparison.Ordinal))
        {
            // Fixed administrator-controlled directory; no user-controlled path components.
            var directory=config["MediaProtection:HlsKeys:SecretDirectory"];
            if(string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Absolute secret mount path required.");
            var path=Path.Combine(Path.GetFullPath(directory),version+".key");
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(stream.Length!=32) throw new InvalidOperationException("Invalid HLS key size.");
            material=new byte[32];
            try
            {
                stream.ReadExactly(material);
                if(stream.ReadByte()!=-1) throw new InvalidOperationException("Invalid HLS key size.");
            }
            catch { CryptographicOperations.ZeroMemory(material); throw; }
        }
        else if(string.Equals(mode, "WrappedSecret", StringComparison.Ordinal)) return new WrappedHlsMasterKeySource(config).Read(version);
        else throw new InvalidOperationException("Unsupported HLS key source.");
        if(material.Length==32) return material;
        CryptographicOperations.ZeroMemory(material);
        throw new InvalidOperationException("HLS master key must be 256 bits.");
    }
}
