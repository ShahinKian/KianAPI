using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record ColdTransitionSource(Guid AssetId,string LocationCode,string Prefix,long SizeBytes,int ObjectCount);
