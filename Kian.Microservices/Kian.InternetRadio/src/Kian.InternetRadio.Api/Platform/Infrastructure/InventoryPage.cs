using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record InventoryPage(IReadOnlyList<InventoryObject> Objects,string? ContinuationToken,long PageBytes);
