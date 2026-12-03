using System.Security.Cryptography;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Transport encryption for proxied TS segments. This is not DRM.
public sealed class HlsSessionEncryption(IConfiguration config)
{
    public const int SegmentsPerKey=10;
    public static bool Enabled(IConfiguration configuration)=>configuration.GetValue<bool>("MediaProtection:HlsAes128Enabled");
    public string ActiveVersion()
    {
        var version=config["MediaProtection:HlsKeys:ActiveVersion"];
        if(!ValidVersion(version)) throw new InvalidOperationException("HLS key version missing.");
        ValidateMaterial(version!);
        return version!;
    }
    public void ValidateMaterial(string version)
    {
        if(!ValidVersion(version)) throw new InvalidOperationException("Invalid HLS key version.");
        var encoded=config[$"MediaProtection:HlsKeys:Versions:{version}"]??throw new InvalidOperationException("Unknown HLS key version.");
        var material=Convert.FromBase64String(encoded);
        try { if(material.Length!=32) throw new InvalidOperationException("HLS master key must be 256 bits."); }
        finally { CryptographicOperations.ZeroMemory(material); }
    }
    public static bool ValidVersion(string? version)=>version is {Length:>0 and <=32} &&
        version.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-');
    public static int Sequence(string segment)=>int.Parse(segment.AsSpan(3,6),System.Globalization.CultureInfo.InvariantCulture);
    public byte[] Derive(PlaybackSession session,Guid variant,string? rendition,int group,string version)
    {
        if(!ValidVersion(version) || group is <0 or >99999 || session.AssetId is null || session.HlsVariantId!=variant || !string.Equals(session.HlsKeyVersion,version,StringComparison.Ordinal))
            throw new InvalidDataException("Invalid key context.");
        var encoded=config[$"MediaProtection:HlsKeys:Versions:{version}"]??throw new InvalidOperationException("Unknown HLS key version.");
        var master=Convert.FromBase64String(encoded);
        try
        {
            if(master.Length!=32) throw new InvalidOperationException("HLS master key must be 256 bits.");
            var info=Encoding.UTF8.GetBytes($"kian:hls:aes128:v1:{version}:{session.TenantId:D}:{session.UserId}:{session.Id:D}:{session.AssetId:D}:{variant:D}:{rendition??"root"}:{group}");
            return HKDF.DeriveKey(HashAlgorithmName.SHA256,master,16,salt:null,info:info);
        }
        finally { CryptographicOperations.ZeroMemory(master); }
    }
    public static byte[] Iv(int sequence)
    {
        if(sequence is <0 or >999999) throw new ArgumentOutOfRangeException(nameof(sequence));
        var iv=new byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(iv.AsSpan(12),sequence);
        return iv;
    }
    public byte[] Encrypt(byte[] bytes,PlaybackSession session,Guid variant,string? rendition,string segment,string version)
    {
        var sequence=Sequence(segment);
        var key=Derive(session,variant,rendition,sequence/SegmentsPerKey,version);
        try
        {
            using var aes=Aes.Create();
            aes.Key=key;
            return aes.EncryptCbc(bytes,Iv(sequence),PaddingMode.PKCS7);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
