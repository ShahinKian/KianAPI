using System.Collections.Concurrent;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record StorageHealthSnapshot(string Code,string State,int ConsecutiveFailures,DateTimeOffset? LastSuccessUtc,
    DateTimeOffset? LastFailureUtc,DateTimeOffset? OpenUntilUtc,long? ProbeMilliseconds);
