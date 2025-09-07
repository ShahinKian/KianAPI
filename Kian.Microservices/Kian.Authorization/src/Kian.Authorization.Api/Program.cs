using Kian.Authorization.Api;
using Kian.Authorization.Business;
using Kian.Core.Extentions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddStartupServices(builder.Configuration);
var app = builder.Build();

// Configure the HTTP request pipeline.
app.AddConfigureApplication();

// add CORS
app.UseCors(x => x
    .SetIsOriginAllowed(origin => true)
    .AllowAnyMethod()
    .AllowAnyHeader()
    .AllowCredentials());

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);

ConfigureDatabase(app);

await app.RunAsync();
void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();
