using Kian.Authorization.Api;
using Kian.Authorization.Business;
using Kian.Core.Extentions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddStartupServices(builder.Configuration);
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("TrustedFrontends", policy =>
    policy.WithOrigins(origins).AllowAnyMethod().AllowAnyHeader()));
var app = builder.Build();

// Configure the HTTP request pipeline.
app.AddConfigureApplication();

// add CORS
app.UseRouting();
app.UseCors("TrustedFrontends");
app.UseAuthentication();
app.UseAuthorization();

//Register all endpoints
RouteGroupBuilder versionedGroup=app.MapGroup("api/v{version:apiVersion}");
versionedGroup.RegisterEndpointDefinitions(typeof(Program).Assembly);

app.MapGet("/internal/session/validate", () => Results.NoContent()).RequireAuthorization();
app.MapGet("/internal/users/{userId:long}/active", async (long userId,
    Kian.Authorization.Business.Services.IUserService users) =>
{
    var user = await users.FindUserAsync(userId);
    return user is { IsActive: true, IsDeleted: false } ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("Admin");
Kian.Authorization.Api.Endpoints.PlatformUserEndpoints.Map(app);
Kian.Authorization.Api.DrmWorkerAuthorization.Map(app);
JwtDiscoveryEndpoints.Map(app);
ConfigureDatabase(app);

await app.RunAsync();
void ConfigureDatabase(IApplicationBuilder app)=>app.ApplicationServices.InitializeDb();
