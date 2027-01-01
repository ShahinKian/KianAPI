#nullable enable
namespace Kian.InternetRadio.Api.Platform.Infrastructure;


public interface IPaymentProvider
{
    string Code {get;}
    bool SupportsCurrency(string currency);
    Task<PaymentProviderSession> CreateAsync(PaymentOrder order,CancellationToken ct);
    Task<VerifiedPayment?> VerifyAsync(string externalId,CancellationToken ct);
}
