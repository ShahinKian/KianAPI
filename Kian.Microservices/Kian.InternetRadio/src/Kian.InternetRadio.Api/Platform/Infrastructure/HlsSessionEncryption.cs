using System.Security.Cryptography;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Transport encryption for proxied TS segments. This is not DRM.
public sealed class HlsSessionEncryption(IConfiguration config,IHlsMasterKeySource keys,RemoteHlsKeyDerivation remote,HlsDerivedKeyCache cache)
{
    public const int SegmentsPerKey=10;
    public static bool Enabled(IConfiguration configuration)=>configuration.GetValue<bool>("MediaProtection:HlsAes128Enabled");
    public async Task<string> ActiveVersionAsync(CancellationToken ct)
    {
        var version=config["MediaProtection:HlsKeys:ActiveVersion"];
        if(!ValidVersion(version)) throw new InvalidOperationException("HLS key version missing.");
        await ValidateMaterialAsync(version!,ct);
        return version!;
    }
    public async Task ValidateMaterialAsync(string version,CancellationToken ct)
    {
        if(!ValidVersion(version)) throw new InvalidOperationException("Invalid HLS key version.");
        if(remote.Enabled) { await remote.ValidateAsync(version,ct); return; }
        var material=keys.Read(version);
        try { if(material.Length!=32) throw new InvalidOperationException("HLS master key must be 256 bits."); }
        finally { CryptographicOperations.ZeroMemory(material); }
    }
    public static bool ValidVersion(string? version)=>version is {Length:>0 and <=32} &&
        version.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-');
    public static int Sequence(string segment)=>int.Parse(segment.AsSpan(3,6),System.Globalization.CultureInfo.InvariantCulture);
    public async Task<byte[]> DeriveAsync(PlaybackSession session,Guid variant,string? rendition,int group,string version,CancellationToken ct)
    {
        if(!ValidVersion(version) || group is <0 or >99999 || session.AssetId is null || session.HlsVariantId!=variant || !string.Equals(session.HlsKeyVersion,version,StringComparison.Ordinal))
            throw new InvalidDataException("Invalid key context.");
        var info=Encoding.UTF8.GetBytes($"kian:hls:aes128:v1:{version}:{session.TenantId:D}:{session.UserId}:{session.Id:D}:{session.AssetId:D}:{variant:D}:{rendition??"root"}:{group}");
        if(remote.Enabled) return await cache.GetAsync(info,version,session.TenantId,session.Id,session.ExpiresUtc,
            token=>remote.DeriveAsync(version,info,token),ct);
        var master=keys.Read(version);
        try
        {
            if(master.Length!=32) throw new InvalidOperationException("HLS master key must be 256 bits.");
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
    public async Task<byte[]> EncryptAsync(byte[] bytes,PlaybackSession session,Guid variant,string? rendition,string segment,string version,CancellationToken ct)
    {
        var sequence=Sequence(segment);
        var key=await DeriveAsync(session,variant,rendition,sequence/SegmentsPerKey,version,ct);
        try
        {
            using var aes=Aes.Create();
            aes.Key=key;
            return aes.EncryptCbc(bytes,Iv(sequence),PaddingMode.PKCS7);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
