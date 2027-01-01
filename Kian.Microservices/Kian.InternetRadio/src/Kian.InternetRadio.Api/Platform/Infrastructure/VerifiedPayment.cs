#nullable enable
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record VerifiedPayment(Guid IntentId,string ExternalId,string TransactionId,string Currency,decimal Amount,DateTimeOffset SettledUtc);
