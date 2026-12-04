using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A separate process role, sharing the processing implementation without hosting HTTP endpoints.
public static class MediaWorkerHost
{
    public static async Task RunAsync(string[] args)
    {
        var builder=Host.CreateApplicationBuilder(args);
        var config=builder.Configuration;
        var media=config.GetConnectionString("Media");
        if (string.IsNullOrWhiteSpace(media) ||
            string.IsNullOrWhiteSpace(config.GetConnectionString("RabbitMQ")) ||
            string.IsNullOrWhiteSpace(config["Storage:S3:Endpoint"]))
            throw new InvalidOperationException("Media worker requires Media, RabbitMQ and S3 configuration.");
        if (!config.GetValue<bool>("MediaWorker:Enabled"))
            throw new InvalidOperationException("Enable MediaWorker:Enabled in the worker process.");
        builder.Services.AddDbContext<MediaAssetDbContext>(options=>options.UseSqlServer(media));
        if (config.GetConnectionString("Commercial") is { Length: > 0 } commercial)
            builder.Services.AddDbContext<CommercialDbContext>(options=>options.UseSqlServer(commercial));
        if (config.GetConnectionString("Library") is { Length: > 0 } library)
            builder.Services.AddDbContext<LibraryDbContext>(options=>options.UseSqlServer(library));
        builder.Services.AddScoped<MediaStorageQuota>();
        PlatformInfrastructure.Register(builder.Services,config);
        if(config.GetValue<bool>("MediaProtection:Drm:PackagingWorkerEnabled"))
        {
            if(string.IsNullOrWhiteSpace(config.GetConnectionString("Library")) ||
                !config.GetValue<bool>("MediaProtection:Drm:PackagingEnabled"))
                throw new InvalidOperationException("DRM packaging worker requires Library and PackagingEnabled.");
            builder.Services.AddHttpClient("drm-provider").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
            { AllowAutoRedirect=false,UseCookies=false,UseProxy=false });
            builder.Services.AddScoped<IDrmLicenseProvider,HttpDrmLicenseProvider>();
            builder.Services.AddScoped<DrmPackagingProcessor>();
            builder.Services.AddScoped<DrmCleanupProcessor>();
            builder.Services.AddHostedService<DrmPackagingWorker>();
        }
        if(config.GetValue<bool>("MediaProtection:Drm:VerificationWorkerEnabled"))
        {
            if(string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
                throw new InvalidOperationException("DRM verification worker requires Library.");
            if(!config.GetValue<bool>("MediaProtection:Drm:PackagingWorkerEnabled"))
            {
                builder.Services.AddHttpClient("drm-provider").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
                { AllowAutoRedirect=false,UseCookies=false,UseProxy=false });
                builder.Services.AddScoped<IDrmLicenseProvider,HttpDrmLicenseProvider>();
            }
            builder.Services.AddScoped<DrmStructuralVerifier>();
            builder.Services.AddScoped<DrmVerificationProcessor>();
            builder.Services.AddHostedService<DrmVerificationWorker>();
        }
        using var host=builder.Build();
        await host.RunAsync();
    }
}
