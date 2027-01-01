using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Exporter;

namespace Kian.InternetRadio.Api.Platform;

// Opt-in metrics only; no request traces, headers, identities, or arbitrary tenant tags.
internal static class ClassroomTelemetry
{
    internal static Uri? Endpoint(string? value)
    {
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri) || !string.Equals(uri.Scheme, "https", StringComparison.Ordinal) ||
            uri.UserInfo.Length!=0 || uri.Query.Length!=0 || uri.Fragment.Length!=0 ||
            !string.Equals(uri.AbsolutePath, "/v1/metrics", StringComparison.Ordinal))return null;
        return uri;
    }
    internal static void Register(IServiceCollection services,IConfiguration config)
    {
        if(!config.GetValue<bool>("Telemetry:Metrics:Enabled"))return;
        var endpoint=Endpoint(config["Telemetry:Metrics:Endpoint"]) ??
            throw new InvalidOperationException("Telemetry requires a trusted HTTPS OTLP /v1/metrics endpoint.");
        services.AddOpenTelemetry()
            .ConfigureResource(resource=>resource.AddService("Kian.InternetRadio"))
            .WithMetrics(metrics=>metrics.AddMeter("Kian.Classroom","Kian.Live")
                .AddOtlpExporter(options=>
                {
                    options.Endpoint=endpoint;
                    options.Protocol=OtlpExportProtocol.HttpProtobuf;
                    options.TimeoutMilliseconds=5000;
                }));
    }
}
