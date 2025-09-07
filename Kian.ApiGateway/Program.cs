using Ocelot.Cache.CacheManager;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
// Load ocelot.json
builder.Configuration
.AddJsonFile("ocelot.auth.json", optional: false, reloadOnChange: true)
.AddJsonFile("ocelot.vod.json", optional: false, reloadOnChange: true);

// Add Ocelot
builder.Services.AddOcelot(builder.Configuration)
.AddCacheManager(x =>
{
    x.WithDictionaryHandle();
});
var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}


await app.UseOcelot();

await app.RunAsync();
