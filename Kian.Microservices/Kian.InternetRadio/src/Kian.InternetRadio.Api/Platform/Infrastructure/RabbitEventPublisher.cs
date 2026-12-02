using System.Text.Json;
using RabbitMQ.Client;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record PlatformEvent(Guid Id, Guid TenantId, string Type, DateTimeOffset CreatedUtc, string Payload);
public interface IPlatformEventPublisher
{
    Task PublishAsync(PlatformEvent message, CancellationToken ct);
}

public sealed class RabbitEventPublisher(ConnectionFactory factory) : IPlatformEventPublisher
{
    public async Task PublishAsync(PlatformEvent message, CancellationToken ct)
    {
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await channel.ExchangeDeclareAsync("kian.events", ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync("kian.media.uploaded", durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync("kian.media.uploaded", "kian.events", "media.uploaded", cancellationToken: ct);
        await channel.BasicPublishAsync("kian.events", message.Type, mandatory: true,
            basicProperties: new BasicProperties { Persistent = true, MessageId = message.Id.ToString("N"), ContentType = "application/json" },
            body: JsonSerializer.SerializeToUtf8Bytes(message), cancellationToken: ct);
    }
}
