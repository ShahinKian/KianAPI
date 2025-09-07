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
var app = builder.Build();
// Configure the HTTP request pipeline.
app.AddConfigureApplication();

// add CORS
app.UseCors("VodCorsPolicy");

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);
ConfigureDatabase(app);
await app.RunAsync();

void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();