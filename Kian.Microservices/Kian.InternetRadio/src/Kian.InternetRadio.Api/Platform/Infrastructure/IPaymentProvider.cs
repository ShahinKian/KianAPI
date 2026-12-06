#nullable enable
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A provider must authenticate and independently verify settlement; browser redirects are not proof.
public sealed record PaymentOrder(Guid TenantId,Guid IntentId,Guid InvoiceId,string Currency,decimal Amount,DateTimeOffset ExpiresUtc);
public sealed record PaymentProviderSession(string ExternalId,Uri CheckoutUri);
public sealed record VerifiedPayment(Guid IntentId,string ExternalId,string TransactionId,string Currency,decimal Amount,DateTimeOffset SettledUtc);
public interface IPaymentProvider
{
    string Code {get;}
    bool SupportsCurrency(string currency);
    Task<PaymentProviderSession> CreateAsync(PaymentOrder order,CancellationToken ct);
    Task<VerifiedPayment?> VerifyAsync(string externalId,CancellationToken ct);
}
