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
        await ModuleDatabaseLayout.ValidateAsync(config, ["Media", "Commercial", "Library", "DefaultConnection"]);
        var media=config.GetConnectionString("Media");
        if (string.IsNullOrWhiteSpace(media) ||
            string.IsNullOrWhiteSpace(config.GetConnectionString("RabbitMQ")) ||
            string.IsNullOrWhiteSpace(config["Storage:S3:Endpoint"]))
            throw new InvalidOperationException("Media worker requires Media, RabbitMQ and S3 configuration.");
        if (!config.GetValue<bool>("MediaWorker:Enabled"))
            throw new InvalidOperationException("Enable MediaWorker:Enabled in the worker process.");
        builder.Services.AddDbContext<MediaAssetDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, media, config));
        if (config.GetConnectionString("Commercial") is { Length: > 0 } commercial)
            builder.Services.AddDbContext<CommercialDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, commercial, config));
        if (config.GetConnectionString("Library") is { Length: > 0 } library)
            builder.Services.AddDbContext<LibraryDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, library, config));
        builder.Services.AddScoped<MediaStorageQuota>();
        PlatformInfrastructure.Register(builder.Services,config);
        RegisterPackaging(builder,config);
        RegisterVerification(builder,config);
        using var host=builder.Build();
        await host.RunAsync();
    }

    private static void RegisterPackaging(HostApplicationBuilder builder,IConfiguration config)
    {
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
    }

    private static void RegisterVerification(HostApplicationBuilder builder,IConfiguration config)
    {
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
            var radio=config.GetConnectionString("DefaultConnection");
            var secret=config["InternalServices:DrmVerification:Token"];
            if(string.IsNullOrWhiteSpace(radio) || string.IsNullOrWhiteSpace(secret) ||
                System.Text.Encoding.UTF8.GetByteCount(secret)<32 ||
                !Uri.TryCreate(config["Authorization:InternalBaseUrl"],UriKind.Absolute,out var authUri) ||
                !string.Equals(authUri.Scheme, "https", StringComparison.Ordinal) || !string.Equals(authUri.AbsolutePath, "/", StringComparison.Ordinal) ||
                !string.IsNullOrEmpty(authUri.UserInfo) || !string.IsNullOrEmpty(authUri.Query) || !string.IsNullOrEmpty(authUri.Fragment))
                throw new InvalidOperationException("DRM verification requires tenant DB, HTTPS authorization and dedicated credential.");
            builder.Services.AddDbContext<Kian.InternetRadio.DataAccess.Context.RadioDbContext>(options=>options.UseSqlServer(radio));
            builder.Services.AddHttpClient<DrmVerificationAuthorization>(client=>
            {
                client.BaseAddress=authUri; client.Timeout=TimeSpan.FromSeconds(3);
            }).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
            { AllowAutoRedirect=false,UseCookies=false,UseProxy=false });
            builder.Services.AddScoped<DrmStructuralVerifier>();
            builder.Services.AddScoped<DrmVerificationProcessor>();
            builder.Services.AddHostedService<DrmVerificationWorker>();
        }
    }
}
