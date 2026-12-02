using Asp.Versioning;
using Asp.Versioning.Builder;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Api;
using Kian.InternetRadio.Business;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddStartupServices(builder.Configuration);
builder.Services.AddCors();
Kian.InternetRadio.Api.Tenancy.TenantSecurity.AddTenantSecurity(builder.Services, builder.Configuration);
var app = builder.Build();
// Configure the HTTP request pipeline.
app.AddConfigureApplication();

// add CORS
app.UseCors("VodCorsPolicy");
app.UseAuthentication();
app.UseAuthorization();

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RequireAuthorization("PlatformAdmin");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);
Kian.InternetRadio.Api.Tenancy.TenantEndpoints.Map(app);
ConfigureDatabase(app);
await app.RunAsync();

void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();