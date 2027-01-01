using RabbitMQ.Client;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record WatermarkJob(Guid TenantId,Guid SessionId,Guid AssetId,Guid VariantId,string? Rendition,string Segment,string SourceHash,DateTimeOffset DeadlineUtc,Guid ReservationId,int Attempt=1);
