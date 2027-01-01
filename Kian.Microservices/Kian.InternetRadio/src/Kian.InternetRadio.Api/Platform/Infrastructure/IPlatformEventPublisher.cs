using System.Text.Json;
using RabbitMQ.Client;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public interface IPlatformEventPublisher
{
    Task PublishAsync(PlatformEvent message, CancellationToken ct);
}
