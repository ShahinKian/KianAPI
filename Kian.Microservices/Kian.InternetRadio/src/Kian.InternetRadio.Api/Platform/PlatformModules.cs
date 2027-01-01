using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlatformModules
{
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<Kian.InternetRadio.Api.Tenancy.TenantPermissionService>();
        services.AddSingleton<LiveHlsBudget>();
        services.AddHttpClient("classroom-runtime").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
        { AllowAutoRedirect=false,UseCookies=false,UseProxy=false });
        services.AddHttpClient("live-hls").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
        { AllowAutoRedirect=false,UseCookies=false,UseProxy=false });
        services.AddHttpClient("drm-provider").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
        {
            AllowAutoRedirect=false,UseCookies=false,UseProxy=false
        });
        services.AddSingleton<Kian.InternetRadio.Api.Platform.Infrastructure.IDrmLicenseProvider,
            Kian.InternetRadio.Api.Platform.Infrastructure.HttpDrmLicenseProvider>();
        services.AddScoped<Kian.InternetRadio.Api.Platform.Infrastructure.DrmStructuralVerifier>();
        services.AddScoped<Kian.InternetRadio.Api.Platform.Infrastructure.MediaStorageQuota>();
        services.AddScoped<Kian.InternetRadio.Api.Platform.Infrastructure.MediaReferenceCheck>();
        if (configuration.GetConnectionString("TenantProfile") is { Length: > 0 } tenantProfile)
            services.AddDbContext<TenantProfileDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, tenantProfile, configuration));
        if (configuration.GetConnectionString("AccessControl") is { Length: > 0 } accessControl)
            services.AddDbContext<AccessControlDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, accessControl, configuration));
        if (configuration.GetConnectionString("Notifications") is { Length: > 0 } notifications)
            services.AddDbContext<NotificationDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, notifications, configuration));
        if (configuration.GetConnectionString("Portal") is { Length: > 0 } portal)
            services.AddDbContext<PortalDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, portal, configuration));
        if (configuration.GetConnectionString("Commercial") is { Length: > 0 } commercial)
            services.AddDbContext<CommercialDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, commercial, configuration));
        if (configuration.GetConnectionString("Media") is { Length: > 0 } media)
            services.AddDbContext<MediaAssetDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, media, configuration));
        if (configuration.GetConnectionString("Library") is { Length: > 0 } library)
        {
            services.AddDbContext<LibraryDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, library, configuration));
            services.AddHostedService<Kian.InternetRadio.Api.Platform.Infrastructure.PlaybackQualityRetentionWorker>();
        }
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("Learning")) &&
            !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Library")))
            services.AddScoped<Kian.Learning.Business.ILearningAccess, LocalLearningAccess>();
        if (HasDrmPackagingDependencies(configuration))
            services.AddScoped<Kian.InternetRadio.Api.Platform.Infrastructure.DrmPackagingProcessor>();
        if (configuration.GetConnectionString("Advertising") is { Length: > 0 } advertising)
        {
            services.AddDbContext<AdvertisingDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, advertising, configuration));
            services.AddScoped<AdDecisionService>();
        }
        if (configuration.GetConnectionString("Learning") is { Length: > 0 } learning)
        {
            services.AddDbContext<LearningDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, learning, configuration));
            services.AddHostedService<ClassroomRevocationWorker>();
            services.AddHostedService<ClassroomRecordingRetentionWorker>();
            services.AddHostedService<ClassroomCaptureRecoveryWorker>();
            services.AddHostedService<ClassroomMultipartRecoveryWorker>();
            services.AddHostedService<ClassroomMultipartCleanupWorker>();
        }
        if (configuration.GetConnectionString("Streaming") is { Length: > 0 } streaming)
            services.AddDbContext<StreamingDbContext>(options => ModuleDatabaseLayout.ConfigureSqlServer(options, streaming, configuration));
    }

    internal static bool HasDrmPackagingDependencies(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Library")) &&
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Media"));

    public static void Map(WebApplication app)
    {
        TenantBootstrapEndpoints.Map(app);
        PlatformStatusEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Notifications")))
            NotificationEndpoints.Map(app);
        MapMedia(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Library")))
        {
            LearningPlatformAccessEndpoints.Map(app);
            LibraryEndpoints.Map(app);
            PlaybackEndpoints.Map(app);
            PlaybackWatermarkEndpoints.Map(app);
            DrmProtectionEndpoints.Map(app);
            if(app.Services.GetService<Kian.InternetRadio.Api.Platform.Infrastructure.HlsSessionEncryption>() is not null)
                HlsKeyLifecycleEndpoints.Map(app);
        }
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("TenantProfile")))
            Kian.InternetRadio.Api.Tenancy.TenantProfileEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("AccessControl")))
            Kian.InternetRadio.Api.Tenancy.AccessControlEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Portal")))
            PortalEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Commercial")))
            CommercialEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Advertising")))
            AdvertisingEndpoints.Map(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Learning")) && !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Library")))
        {
            LearningEndpoints.Map(app);
            ClassroomPresenceEndpoints.MapWebhook(app);
            ClassroomOperationsEndpoints.Map(app);
        }
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Streaming")))
        {
            StreamingEndpoints.Map(app);
            BroadcastEndpoints.Map(app);
        }
    }
    private static void MapMedia(WebApplication app)
    {
        if (app.Services.GetService<Kian.InternetRadio.Api.Platform.Infrastructure.IPrivateMediaStore>() != null &&
            !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Media")) &&
            !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Library")))
        {
            MediaAssetEndpoints.Map(app);
            MultipartMediaEndpoints.Map(app);
            HlsEndpoints.Map(app);
            DrmPlaybackEndpoints.Map(app);
            MediaPreviewEndpoints.Map(app);
            MediaCoverEndpoints.Map(app);
            MediaCaptionEndpoints.Map(app);
            MediaTrackEndpoints.Map(app);
            MediaWatermarkEndpoints.Map(app);
            MediaJobEndpoints.Map(app);
            MediaInventoryEndpoints.Map(app);
            MediaStorageLocationEndpoints.Map(app);
            MediaQuarantineEndpoints.Map(app);
            MediaRetentionEndpoints.Map(app);
            MediaVariantDisposalEndpoints.Map(app);
            MediaReplicaEndpoints.Map(app);
            MediaColdRestoreEndpoints.Map(app);
            HlsColdRestoreEndpoints.Map(app);
            MediaColdTransitionEndpoints.Map(app);
            MediaRelocationEndpoints.Map(app);
            MediaVariantReplicaEndpoints.Map(app);
            MediaVariantRelocationEndpoints.Map(app);
            MediaReplicaDisposalEndpoints.Map(app);
            MediaCapacityReconciliationEndpoints.Map(app);
        }
    }
}
