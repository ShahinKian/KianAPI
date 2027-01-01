using System.Text;
using System.Text.Json.Nodes;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options => options.AddPolicy("Frontends", policy =>
    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

var routes = new JsonArray();
foreach (var file in new[] { "ocelot.auth.json", "ocelot.vod.json" })
{
    var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(builder.Environment.ContentRootPath, file)))
        ?? throw new InvalidOperationException("Invalid gateway configuration.");
    var source = config["Routes"]?.AsArray() ?? throw new InvalidOperationException("Missing routes.");
    var host = file == "ocelot.auth.json"
        ? builder.Configuration["Downstream:AuthorizationHost"] ?? "localhost"
        : builder.Configuration["Downstream:RadioHost"] ?? "localhost";
    var port = file == "ocelot.auth.json"
        ? builder.Configuration.GetValue("Downstream:AuthorizationPort", 5001)
        : builder.Configuration.GetValue("Downstream:RadioPort", 5002);
    foreach (var route in source)
    {
        var copy = route!.DeepClone();
        if (copy["UpstreamPathTemplate"]?.ToString().Contains("logout/", StringComparison.OrdinalIgnoreCase) == true)
            continue;
        copy["DownstreamHostAndPorts"] = new JsonArray(new JsonObject { ["Host"] = host, ["Port"] = port });
        routes.Add(copy);
    }
}
// Split LMS-owned routes only when explicitly enabled. Media/provider integrations
// keep using the existing Radio catch-all against the same verified grouped database.
if (builder.Configuration.GetValue<bool>("Downstream:LearningEnabled"))
{
    var learningHost = builder.Configuration["Downstream:LearningHost"] ?? "localhost";
    var learningPort = builder.Configuration.GetValue("Downstream:LearningPort", 5009);
    var learningScheme = builder.Configuration["Downstream:LearningScheme"] ?? "http";
    if (learningPort is < 1 or > 65535 || Uri.CheckHostName(learningHost) == UriHostNameType.Unknown ||
        !Uri.TryCreate(learningScheme + "://" + learningHost + ":" + learningPort, UriKind.Absolute, out var learningOrigin) ||
        !(string.Equals(learningOrigin.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ||
          (string.Equals(learningOrigin.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && learningOrigin.IsLoopback)))
        throw new InvalidOperationException("Learning gateway routing requires HTTPS or loopback HTTP.");
    var learning = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(builder.Environment.ContentRootPath, "ocelot.learning.json")));
    var learningRoutes = learning?["Routes"]?.AsArray() ?? throw new InvalidOperationException("Missing Learning routes.");
    foreach (var route in learningRoutes)
    {
        var copy = route!.DeepClone();
        copy["DownstreamScheme"] = learningScheme;
        copy["DownstreamHostAndPorts"] = new JsonArray(new JsonObject { ["Host"] = learningHost, ["Port"] = learningPort });
        routes.Add(copy);
    }
}
var radioHost = builder.Configuration["Downstream:RadioHost"] ?? "localhost";
var radioPort = builder.Configuration.GetValue("Downstream:RadioPort", 5002);
foreach (var path in new[] { "/tenants", "/tenants/{everything}" })
{
    routes.Add(new JsonObject
    {
        ["UpstreamPathTemplate"] = "/gateway" + path,
        ["UpstreamHttpMethod"] = new JsonArray("GET", "POST", "PUT", "DELETE", "PATCH"),
        ["DownstreamPathTemplate"] = "/api/v1" + path,
        ["DownstreamScheme"] = "http",
        ["DownstreamHostAndPorts"] = new JsonArray(new JsonObject { ["Host"] = radioHost, ["Port"] = radioPort })
    });
}
routes.Add(new JsonObject
{
    ["UpstreamPathTemplate"] = "/gateway/Auth/logout",
    ["UpstreamHttpMethod"] = new JsonArray("POST"),
    ["DownstreamPathTemplate"] = "/api/v1/Auth/logout",
    ["DownstreamScheme"] = "http",
    ["DownstreamHostAndPorts"] = new JsonArray(new JsonObject
    {
        ["Host"] = builder.Configuration["Downstream:AuthorizationHost"] ?? "localhost",
        ["Port"] = builder.Configuration.GetValue("Downstream:AuthorizationPort", 5001)
    })
});
routes.Add(new JsonObject
{
    ["UpstreamPathTemplate"] = "/gateway/portal/resolve",
    ["UpstreamHttpMethod"] = new JsonArray("GET"),
    ["DownstreamPathTemplate"] = "/api/v1/portal/resolve",
    ["DownstreamScheme"] = "http",
    ["DownstreamHostAndPorts"] = new JsonArray(new JsonObject { ["Host"] = radioHost, ["Port"] = radioPort })
});
var merged = new JsonObject { ["Routes"] = routes };
builder.Configuration.AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(merged.ToJsonString())));
builder.Services.AddOcelot(builder.Configuration);
var app = builder.Build();
app.UseCors("Frontends");
app.Use(async (http, next) =>
{
    // The broad tenant route must not publish the private service-to-service decisions.
    if (http.Request.Path.StartsWithSegments("/gateway/tenants", StringComparison.OrdinalIgnoreCase, out var remainder))
    {
        var segments = (remainder.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length >= 3 && string.Equals(segments[1], "learning", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(segments[2], "internal", StringComparison.OrdinalIgnoreCase))
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
    }
    await next(http);
});
if (app.Environment.IsDevelopment()) app.MapOpenApi();
await app.UseOcelot();
await app.RunAsync();
