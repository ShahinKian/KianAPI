using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record HlsManifestHandle(MediaStorageTarget Target,string Prefix,GetObjectResponse Response);
