using Amazon.Runtime;
using Amazon.S3;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record MediaStorageTarget(IAmazonS3 Client,PrivateMediaOptions Options);
