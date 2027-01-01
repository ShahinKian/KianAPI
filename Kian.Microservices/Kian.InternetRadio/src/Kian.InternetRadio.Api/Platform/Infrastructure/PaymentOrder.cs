#nullable enable
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A provider must authenticate and independently verify settlement; browser redirects are not proof.
public sealed record PaymentOrder(Guid TenantId,Guid IntentId,Guid InvoiceId,string Currency,decimal Amount,DateTimeOffset ExpiresUtc);
