using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record StorageUsage(long OriginalBytes,long VariantBytes,long? LimitBytes,bool EnforcementEnabled,long ReservedDerivativeBytes);
