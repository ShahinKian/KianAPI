#nullable enable
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record PaymentProviderSession(string ExternalId,Uri CheckoutUri);
