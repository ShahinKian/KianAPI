using System.Security.Claims;
using System.Threading.RateLimiting;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.Learning.Api;
using Kian.Learning.Business;
using Kian.Learning.DataAccess;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
if (!builder.Configuration.GetValue<bool>("Learning:Enabled") ||
    !string.Equals(builder.Configuration["DatabaseLayout:Mode"], "Grouped", StringComparison.Ordinal))
    throw new InvalidOperationException("Standalone Learning requires explicit enablement and grouped staging mode.");
var connection = builder.Configuration.GetConnectionString("Learning")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:Learning.");
await LearningDatabase.ValidateAsync(connection, builder.Configuration["DatabaseLayout:Prefix"]);

var origin = builder.Configuration["Learning:PlatformOrigin"];
if (!Uri.TryCreate(origin, UriKind.Absolute, out var platform) ||
    (!string.Equals(platform.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) &&
     !(string.Equals(platform.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && platform.IsLoopback)) ||
    !string.IsNullOrEmpty(platform.UserInfo) || !string.IsNullOrEmpty(platform.Query) ||
    !string.IsNullOrEmpty(platform.Fragment) || !string.Equals(platform.AbsolutePath, "/", StringComparison.Ordinal))
    throw new InvalidOperationException("Configure Learning:PlatformOrigin as HTTPS or loopback HTTP.");

var serviceToken = builder.Configuration[LearningInternalCredential.ConfigurationKey];
if (!LearningInternalCredential.IsValid(serviceToken))
    throw new InvalidOperationException("Configure InternalServices:Learning:Token with 32 random bytes encoded as 64 hex digits.");
builder.Services.AddSingleton(new LearningServiceCredential(serviceToken!));
TenantSecurity.AddTenantSecurity(builder.Services, builder.Configuration);
builder.Services.AddDbContext<LearningDbContext>(options => LearningDatabase.Configure(options, connection));
builder.Services.AddHttpContextAccessor();
// Hosting-startup forwarded headers can rewrite the peer before application middleware.
if (builder.Configuration.GetValue<bool>("RegionalAccess:TrustedEdge:Enabled") &&
    (builder.Configuration.GetValue<bool>("FORWARDEDHEADERS_ENABLED") ||
     builder.Configuration.GetValue<bool>("ASPNETCORE_FORWARDEDHEADERS_ENABLED")))
    throw new InvalidOperationException("Regional LMS access requires the original edge connection peer.");
builder.Services.AddSingleton<TrustedRegionResolver>();
builder.Services.AddHttpClient<RemoteLearningAccess>(client =>
{
    client.BaseAddress = platform;
    client.Timeout = TimeSpan.FromSeconds(5);
    client.MaxResponseContentBufferSize = 4096;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false, UseCookies = false, UseProxy = false
});
builder.Services.AddScoped<ILearningAccess>(services => services.GetRequiredService<RemoteLearningAccess>());
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("tenant-api", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddHealthChecks();
var app = builder.Build();
app.UseMiddleware<TrustedRegionPeerMiddleware>();
app.Use(async (http, next) =>
{
    try { await next(http); }
    catch (LearningDependencyUnavailableException) when (!http.Response.HasStarted)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
    }
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<TrustedRegionMiddleware>();
app.MapHealthChecks("/health/live");
var group = app.MapGroup("/api/v1/tenants/{tenant:guid}/learning").RequireAuthorization().RequireRateLimiting("tenant-api");
LearningAcademicEndpoints.Map(group);
await app.RunAsync();
