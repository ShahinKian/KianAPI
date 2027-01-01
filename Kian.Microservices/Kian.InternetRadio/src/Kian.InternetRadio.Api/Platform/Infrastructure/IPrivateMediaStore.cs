using Amazon.S3;
using Amazon.S3.Model;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public interface IPrivateMediaStore
{
    Task<string> UploadAsync(Guid tenant, Guid asset, Stream body, string contentType, CancellationToken ct);
    string CreateReadUrl(Guid tenant, Guid asset, TimeSpan lifetime);
}
