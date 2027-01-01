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
if (app.Environment.IsDevelopment()) app.MapOpenApi();
await app.UseOcelot();
await app.RunAsync();
