using Amazon.S3;
using Amazon.Runtime;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class PlatformInfrastructure
{
    public static void Register(IServiceCollection services, IConfiguration config)
    {
        var redis = config.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redis)) services.AddDistributedMemoryCache();
        else services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = "kian:"; });
        services.AddScoped<TenantCache>();

        if (config.GetConnectionString("RabbitMQ") is { Length: > 0 } broker)
        {
            services.AddSingleton(new ConnectionFactory { Uri = new Uri(broker) });
            services.AddSingleton<IPlatformEventPublisher, RabbitEventPublisher>();
            if (config.GetValue("MediaWorker:OutboxEnabled", true) && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
                services.AddHostedService<MediaOutboxWorker>();
        }

        if (config["Storage:S3:Endpoint"] is { Length: > 0 } endpoint)
        {
            var key = config["Storage:S3:AccessKey"] ?? throw new InvalidOperationException("S3 access key missing.");
            var secret = config["Storage:S3:SecretKey"] ?? throw new InvalidOperationException("S3 secret missing.");
            var bucket = config["Storage:S3:Bucket"] ?? throw new InvalidOperationException("S3 bucket missing.");
            services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(new BasicAWSCredentials(key, secret),
                new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" }));
            services.AddSingleton(new PrivateMediaOptions(bucket));
            services.AddSingleton<MediaStorageRouter>();
            services.AddSingleton<StorageHealthRegistry>();
            RegisterProtection(services,config,redis);
            if(config.GetValue<bool>("Storage:HealthMonitoringEnabled")) services.AddHostedService<StorageHealthWorker>();
            services.AddSingleton<IPrivateMediaStore, S3MediaStore>();
            services.AddSingleton<HlsTranscoder>();
            services.AddSingleton<MediaPreviewGenerator>();
            services.AddSingleton<MediaProcessingLease>();
            services.AddSingleton<DerivativeReservationService>();
            services.AddSingleton<MultipartMediaStore>();
            services.AddSingleton<MediaInventoryService>();
            RegisterMaintenance(services,config);
        }
    }
    private static void RegisterProtection(IServiceCollection services,IConfiguration config,string? redis)
    {
        services.AddSingleton<HlsSegmentConcurrency>();
        services.AddSingleton<SessionSegmentWatermark>();
        services.AddSingleton<SessionWatermarkCache>();
        services.AddSingleton<IHlsMasterKeySource,HlsMasterKeySource>();
        services.AddHttpClient("hls-key-service").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
        {
            AllowAutoRedirect=false,UseCookies=false,UseProxy=false
        });
        services.AddSingleton<RemoteHlsKeyDerivation>();
        services.AddSingleton<HlsDerivedKeyCache>();
        services.AddHostedService<HlsDerivedKeyCacheSweeper>();
        services.AddSingleton<HlsSessionEncryption>();
        if(config.GetValue<bool>("MediaProtection:ScheduledKeyRotationEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
            services.AddHostedService<HlsKeyRotationWorker>();
        if(config.GetValue<bool>("MediaProtection:DistributedWatermarkCacheEnabled") && !config.GetValue<bool>("MediaProtection:DistributedWatermarkAdmissionEnabled"))
            throw new InvalidOperationException("Shared watermark cache requires distributed admission.");
        if(config.GetValue<bool>("MediaProtection:DistributedWatermarkAdmissionEnabled"))
        {
            if(string.IsNullOrWhiteSpace(redis)) throw new InvalidOperationException("Distributed watermark admission requires Redis.");
            services.AddSingleton<IConnectionMultiplexer>(_=>ConnectionMultiplexer.Connect(redis));
            services.AddSingleton<DistributedWatermarkAdmission>();
            if(config.GetValue<bool>("MediaProtection:DistributedWatermarkCacheEnabled"))
            {
                services.AddSingleton<DistributedWatermarkCache>();
                services.AddHostedService<DistributedWatermarkCacheSweeper>();
            }
        }
        if(config.GetValue<bool>("MediaProtection:QueuedWatermarkEnabled"))
        {
            if(!config.GetValue<bool>("MediaProtection:DistributedWatermarkCacheEnabled") ||
                !config.GetValue<bool>("MediaProtection:DistributedWatermarkAdmissionEnabled") ||
                string.IsNullOrWhiteSpace(config.GetConnectionString("RabbitMQ")) ||
                string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
                throw new InvalidOperationException("Queued watermark requires RabbitMQ, Library and distributed watermark cache/admission.");
            services.AddSingleton<WatermarkQueueReservation>();
            services.AddSingleton<WatermarkJobQueue>();
            if(config.GetValue<bool>("MediaProtection:WatermarkWorkerEnabled"))
                services.AddHostedService<WatermarkJobWorker>();
        }
    }

    private static void RegisterMaintenance(IServiceCollection services,IConfiguration config)
    {
        if(config.GetValue<bool>("MediaMaintenance:ColdTransitionObservationEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<ColdTransitionObserver>();
        if(config.GetValue<bool>("MediaMaintenance:ColdTransitionEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")) && !string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
            services.AddHostedService<ColdTransitionWorker>();
        if(config.GetValue<bool>("MediaMaintenance:HlsColdRestoreEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<HlsColdRestoreWorker>();
        if(config.GetValue<bool>("MediaMaintenance:ColdRestoreEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<MediaColdRestoreWorker>();
        if(config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") && config.GetValue<bool>("MediaMaintenance:HlsRelocationCopyEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")) && !string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
            services.AddHostedService<HlsRelocationWorker>();
        if(config.GetValue<bool>("MediaMaintenance:DisposalWorkerEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")) && !string.IsNullOrWhiteSpace(config.GetConnectionString("Library")))
            services.AddHostedService<MediaDisposalWorker>();
        if(config.GetValue<bool>("MediaMaintenance:RelocationEnabled") && config.GetValue<bool>("MediaMaintenance:RelocationCopyEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<MediaRelocationWorker>();
        if(config.GetValue<bool>("MediaWorker:ReplicaEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<MediaReplicaWorker>();
        if(config.GetValue<bool>("MediaWorker:VariantReplicaEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<HlsReplicaWorker>();
        if (config.GetValue<bool>("MediaWorker:CleanupEnabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")))
            services.AddHostedService<ExpiredMultipartWorker>();
        if (config.GetValue<bool>("MediaWorker:Enabled") && !string.IsNullOrWhiteSpace(config.GetConnectionString("Media")) && !string.IsNullOrWhiteSpace(config.GetConnectionString("RabbitMQ")))
            services.AddHostedService<MediaValidationWorker>();
    }
}
