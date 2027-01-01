using Amazon.S3;
using Amazon.S3.Model;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record UploadedMediaPart(int Number, string ETag, long Size);
