using Asp.Versioning;
using Asp.Versioning.Builder;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Api;
using Kian.InternetRadio.Business;
using Microsoft.OpenApi.Models;
using Kian.InternetRadio.Api.Tenancy;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddStartupServices(builder.Configuration);
builder.Services.AddCors();
builder.Services.AddSingleton(DeploymentSettings.Read(builder.Configuration));
builder.Services.AddScoped<TenantAccess>();
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(options => options.AddFixedWindowLimiter("tenant-api", limiter =>
{
    limiter.PermitLimit = 300;
    limiter.Window = TimeSpan.FromMinutes(1);
    limiter.QueueLimit = 0;
}));
Kian.InternetRadio.Api.Tenancy.TenantSecurity.AddTenantSecurity(builder.Services, builder.Configuration);
var app = builder.Build();
// Configure the HTTP request pipeline.
app.AddConfigureApplication(serveStaticFiles: false);

// add CORS
app.UseCors("VodCorsPolicy");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapHealthChecks("/health/live");

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RequireAuthorization("PlatformAdmin");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);
Kian.InternetRadio.Api.Tenancy.TenantEndpoints.Map(app);
ConfigureDatabase(app);
await app.RunAsync();

void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();