#nullable enable
using System.Security.Cryptography;
using System.Text;

namespace Kian.Authorization.Api;

public static class DrmServiceCredential
{
    public static bool Configured(string? secret)=>!string.IsNullOrWhiteSpace(secret) &&
        secret.Length<=1017 && Encoding.UTF8.GetByteCount(secret)>=32 &&
        secret.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '+' or '/' or '=');
    public static bool Matches(string? secret,string header)
    {
        return Configured(secret) && header.Length<=1024 && header.StartsWith("Bearer ",StringComparison.Ordinal) &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])),
                SHA256.HashData(Encoding.UTF8.GetBytes(secret!)));
    }
}
