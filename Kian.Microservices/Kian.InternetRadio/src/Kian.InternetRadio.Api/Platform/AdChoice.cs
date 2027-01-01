using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public sealed record AdChoice(Guid DeliveryId, Guid CreativeId, int DurationSeconds, DateTimeOffset ExpiresUtc);
