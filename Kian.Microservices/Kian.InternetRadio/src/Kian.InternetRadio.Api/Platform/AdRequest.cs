using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public sealed record AdRequest(Guid SessionId, string BreakKey, string Placement, Guid? ContentId, string MediaKind, int ContentDurationSeconds = 0, int MaximumAdSeconds = 300);
