using System.Text.Json;
using RabbitMQ.Client;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record PlatformEvent(Guid Id, Guid TenantId, string Type, DateTimeOffset CreatedUtc, string Payload);
