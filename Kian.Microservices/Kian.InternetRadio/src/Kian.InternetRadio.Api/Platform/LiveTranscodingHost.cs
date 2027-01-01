#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveTranscodingHost
{
    internal static async Task RunAsync(string[] args)
    {
        var builder=Host.CreateApplicationBuilder(args);
        var config=builder.Configuration;
        await ModuleDatabaseLayout.ValidateAsync(config, ["Streaming"]);
        var connection=config.GetConnectionString("Streaming");
        var secret=config["LiveStreaming:Transcoding:RelaySecret"];
        if(!config.GetValue<bool>("LiveStreaming:Transcoding:ProbeEnabled") ||
            string.IsNullOrWhiteSpace(connection) || secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException("Live probe worker requires explicit enablement, Streaming DB and dedicated relay secret.");
        var global=config.GetValue("LiveStreaming:Transcoding:GlobalUnits",4);
        var tenant=config.GetValue("LiveStreaming:Transcoding:TenantUnits",2);
        if(global is <1 or >64 || tenant<1 || tenant>global)throw new InvalidOperationException("Invalid encoder limits.");
        if(config.GetValue<bool>("LiveStreaming:Transcoding:VideoProbeEnabled") &&
            (!config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled") || tenant<LiveVideoProbe.MaximumUnits))
            throw new InvalidOperationException("Video diagnostics require output mode and five tenant capacity units.");
        if(config.GetValue<bool>("LiveStreaming:Recording:SequentialCaptureEnabled") &&
            (!config.GetValue<bool>("LiveStreaming:Recording:Enabled") || !config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled") ||
             !config.GetValue<bool>("LiveStreaming:Transcoding:SnapshotPublishingEnabled") || tenant<2 ||
             string.IsNullOrWhiteSpace(config["LiveStreaming:Recording:Root"]) || string.IsNullOrWhiteSpace(config["LiveStreaming:Transcoding:SnapshotRoot"])))
            throw new InvalidOperationException("Sequential capture requires private archive, snapshot and output mode.");
        builder.Services.AddDbContext<StreamingDbContext>(o => ModuleDatabaseLayout.ConfigureSqlServer(o, connection, config));
        builder.Services.AddSingleton(new LiveTranscodingWorker(global,tenant));
        builder.Services.AddHostedService<LiveTranscodingScheduler>();
        using var host=builder.Build();
        await host.RunAsync();
    }
}
