using Asp.Versioning;
using Asp.Versioning.Builder;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Api;
using Kian.InternetRadio.Business;
using Kian.InternetRadio.Api.Tenancy;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using System.Security.Claims;

if (args.Contains("--hls-key-service", StringComparer.Ordinal))
{
    await Kian.InternetRadio.Api.Platform.Infrastructure.HlsKeyServiceHost.RunAsync(
        args.Where(x => x != "--hls-key-service").ToArray());
    return;
}

if (args.Contains("--media-worker", StringComparer.Ordinal))
{
    await Kian.InternetRadio.Api.Platform.Infrastructure.MediaWorkerHost.RunAsync(
        args.Where(x => x != "--media-worker").ToArray());
    return;
}

if (args.Contains("--live-transcoding-worker", StringComparer.Ordinal))
{
    await Kian.InternetRadio.Api.Platform.LiveTranscodingHost.RunAsync(
        args.Where(x => x != "--live-transcoding-worker").ToArray());
    return;
}

var builder = WebApplication.CreateBuilder(args);
await Kian.InternetRadio.DataAccess.Platform.ModuleDatabaseLayout.ValidateAllAsync(builder.Configuration);

// Add services to the container.
builder.Services.AddStartupServices(builder.Configuration);
builder.Services.AddCors();

builder.Services.AddScoped<TenantAccess>();
builder.Services.AddSingleton<Kian.InternetRadio.Api.Platform.Infrastructure.TrustedRegionResolver>();
builder.Services.AddScoped<TenantMembershipService>();
builder.Services.AddHealthChecks();
Kian.InternetRadio.Api.Platform.ClassroomTelemetry.Register(builder.Services,builder.Configuration);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("tenant-api", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});
Kian.InternetRadio.Api.Tenancy.TenantSecurity.AddTenantSecurity(builder.Services, builder.Configuration);
Kian.InternetRadio.Api.Platform.PlatformModules.Register(builder.Services, builder.Configuration);
Kian.InternetRadio.Api.Platform.Infrastructure.PlatformInfrastructure.Register(builder.Services, builder.Configuration);
var app = builder.Build();
// Configure the HTTP request pipeline.
app.UseMiddleware<Kian.InternetRadio.Api.Platform.Infrastructure.TrustedRegionPeerMiddleware>();
app.AddConfigureApplication(serveStaticFiles: false);

// add CORS
app.UseRouting();
app.UseCors("VodCorsPolicy");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<TenantModuleGate>();
app.UseMiddleware<TenantLocalizationMiddleware>();
app.UseMiddleware<Kian.InternetRadio.Api.Platform.Infrastructure.TrustedRegionMiddleware>();
app.MapHealthChecks("/health/live");

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RequireAuthorization("PlatformAdmin");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);
Kian.InternetRadio.Api.Tenancy.TenantEndpoints.Map(app);
Kian.InternetRadio.Api.Platform.PlatformModules.Map(app);
ConfigureDatabase(app);
await app.RunAsync();

void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();