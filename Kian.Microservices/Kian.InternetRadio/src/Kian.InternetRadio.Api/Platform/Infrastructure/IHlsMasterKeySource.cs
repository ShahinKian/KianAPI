using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public interface IHlsMasterKeySource
{
    // Caller owns the returned buffer and must zero it after use.
    byte[] Read(string version);
}
