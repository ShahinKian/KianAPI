#nullable enable
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Kian.Learning.Api;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Kian.Learning.Business;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Kian.InternetRadio.DataAccess.Platform;

var tenant = Guid.NewGuid();
var center = Guid.NewGuid();
var content = Guid.NewGuid();
var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "12")], "fixture"));
var http = new DefaultHttpContext { User = user };
http.Request.Headers.Authorization = "Bearer fixture-token";
http.Request.Headers.UserAgent = "fixture-client";
http.Request.Headers.AcceptLanguage = "fa-IR";
var regionConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
{
    ["RegionalAccess:TrustedEdge:Enabled"] = "true",
    ["RegionalAccess:TrustedEdge:Peers:0"] = "192.0.2.10",
    ["RegionalAccess:HlsEnabled"] = "true",
    ["Storage:HlsSegmentProxyEnabled"] = "true"
}).Build();
using var requestServices = new ServiceCollection().AddSingleton<IConfiguration>(regionConfig).BuildServiceProvider();
http.RequestServices = requestServices;
var regionResolver = new TrustedRegionResolver(regionConfig);
var peerMiddleware = new TrustedRegionPeerMiddleware(_ => Task.CompletedTask);
var regionMiddleware = new TrustedRegionMiddleware(_ => Task.CompletedTask);
var accessor = new HttpContextAccessor { HttpContext = http };
using var handler = new FixtureHandler();
using var client = new HttpClient(handler) { BaseAddress = new Uri("https://platform.invalid/") };
var access = new RemoteLearningAccess(client, accessor, new LearningServiceCredential(new string('a',64)));
var ct = CancellationToken.None;
Check(await access.CanAccessCenterAsync(user, tenant, center, false, ct), "member read");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/access", "tenant and center propagated");
Check(handler.Bearer == "fixture-token" && handler.Agent == "fixture-client" && handler.Language == "fa-IR", "original caller context");
Check(handler.ServiceToken == new string('a',64), "dedicated LMS credential forwarded");
Check(access.Culture == "fa-IR" && http.Response.Headers["X-Kian-Culture"] == "fa-IR", "locale parity");
Check(!await access.CanAccessCenterAsync(user, tenant, center, true, ct), "member cannot write");
handler.Json = """{"allowed":true,"owner":true,"culture":"fa-IR"}""";
Check(await access.CanAccessCenterAsync(user, tenant, center, true, ct), "owner write");
handler.Status = HttpStatusCode.NoContent;
Check(await access.CanAccessTenantAsync(user, tenant, ct), "tenant access");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/access", "scoped tenant decision");
Check(await access.CanManageTenantAsync(user, tenant, ct), "tenant management");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/manage", "scoped management decision");
Check(await access.IsTenantMemberAsync(user, tenant, 42, ct), "target member");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/members/42", "target member contract");
Check(!await access.IsTenantMemberAsync(user, tenant, 0, ct), "invalid target member");
Check(await access.ContentMatchesAsync(user, tenant, center, content, "Video", ct), "media match");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}?kind=Video", "scoped media contract");
Check(!await access.ContentMatchesAsync(user, tenant, center, content, "Offline", ct), "invalid media kind");
// Only a country resolved from the actual trusted edge may be forwarded to media.
http.Request.Headers["X-Kian-Edge-Country"] = "DE";
http.Request.Headers[LearningInternalCredential.VerifiedCountryHeader] = "DE";
http.Connection.RemoteIpAddress = IPAddress.Loopback;
await peerMiddleware.InvokeAsync(http);
await regionMiddleware.InvokeAsync(http, regionResolver);
Check(await access.CanRecordMediaProgressAsync(http, tenant, center, content, ct), "media progress contract");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}/progress-access", "progress decision scope");
Check(handler.VerifiedCountry is null && !handler.RawRegionForwarded, "untrusted region headers stripped");
http.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
await peerMiddleware.InvokeAsync(http);
await regionMiddleware.InvokeAsync(http, regionResolver);
Check(await access.CanRecordMediaProgressAsync(http, tenant, center, content, ct), "trusted region request");
Check(handler.VerifiedCountry == "DE" && !handler.RawRegionForwarded, "only resolved region forwarded");
regionConfig["Storage:HlsSegmentProxyEnabled"] = "false";
Check(await access.CanRecordMediaProgressAsync(http, tenant, center, content, ct) && handler.VerifiedCountry is null, "region feature disabled");
regionConfig["Storage:HlsSegmentProxyEnabled"] = "true";
http.Request.Headers["X-Kian-Edge-Country"] = new Microsoft.Extensions.Primitives.StringValues(new[] { "DE", "FR" });
await regionMiddleware.InvokeAsync(http, regionResolver);
Check(await access.CanRecordMediaProgressAsync(http, tenant, center, content, ct) && handler.VerifiedCountry is null, "ambiguous country denied");
handler.Status = HttpStatusCode.NotFound;
Check(!await access.CanRecordMediaProgressAsync(http, tenant, center, content, ct), "media progress access denied");
Check(!await access.CanAccessCenterAsync(user, tenant, center, false, ct), "access denial");
Check(!await access.CanManageTenantAsync(user, tenant, ct), "management denied");
handler.Status = HttpStatusCode.ServiceUnavailable;
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, true, ct), "dependency unavailable");
await RejectAsync(() => access.CanRecordMediaProgressAsync(http, tenant, center, content, ct), "media progress dependency unavailable");
handler.Status = HttpStatusCode.OK;
handler.Json = """{"owner":true}""";
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, true, ct), "incomplete decision");
http.Request.Headers.Remove("Authorization");
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, false, ct), "missing bearer");
Check(!LearningInternalCredential.Matches(new string('a',64),new string('b',64)), "wrong service credential");
Check(!LearningInternalCredential.Matches(new string('a',64),"invalid"), "malformed service credential");
Check(LearningInternalCredential.Matches(new string('a',64),new string('A',64)), "valid credential bytes");

// Materialize the standalone route inventory with DI, without opening SQL or HTTP connections.
var builder = WebApplication.CreateBuilder();
builder.Services.AddAuthorization();
builder.Services.AddDbContext<LearningDbContext>(options =>
    options.UseSqlServer("Server=127.0.0.1;Database=LearningFixture;Integrated Security=True;Encrypt=True"));
builder.Services.AddSingleton<ILearningAccess>(access);
await using var app = builder.Build();
LearningAcademicEndpoints.Map(app.MapGroup("/api/v1/tenants/{tenant:guid}/learning").RequireAuthorization());
var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();
var routes = endpoints.SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
        .Select(method => method + " " + endpoint.RoutePattern.RawText)).ToArray();
Check(routes.Length == 61 && routes.Distinct(StringComparer.Ordinal).Count() == 61, "61 unique LMS routes");
Check(routes.Any(route => route.StartsWith("POST ", StringComparison.Ordinal) && route.EndsWith("/assessments/{assessment:guid}/submit", StringComparison.Ordinal)), "assessment submit mapped");
Check(routes.Any(route => route.StartsWith("PUT ", StringComparison.Ordinal) && route.EndsWith("/orders/{order:guid}/confirm", StringComparison.Ordinal)), "manual confirmation mapped");
Check(endpoints.Single(endpoint => endpoint.RoutePattern.RawText!.EndsWith("/orders/{order:guid}/confirm", StringComparison.Ordinal))
    .Metadata.GetOrderedMetadata<IAuthorizeData>().Any(policy => policy.Policy == "PlatformAdmin"), "manual confirmation requires PlatformAdmin");
Check(routes.Any(route => route.StartsWith("POST ", StringComparison.Ordinal) && route.EndsWith("/courses/{course:guid}/sessions", StringComparison.Ordinal)), "classroom scheduling mapped");
Check(routes.Any(route => route.StartsWith("PUT ", StringComparison.Ordinal) && route.EndsWith("/attendance/{actor:long}", StringComparison.Ordinal)), "classroom attendance mapped");
Check(routes.Any(route => route.StartsWith("PUT ", StringComparison.Ordinal) && route.EndsWith("/lessons/{lesson:guid}/progress", StringComparison.Ordinal)), "licensed progress write mapped");
Check(routes.Any(route => route.StartsWith("GET ", StringComparison.Ordinal) && route.EndsWith("/interactive/policy", StringComparison.Ordinal)), "interactive policy read mapped");
Check(routes.Any(route => route.StartsWith("POST ", StringComparison.Ordinal) && route.EndsWith("/interactive/join", StringComparison.Ordinal)), "interactive join mapped");
using var manifestStream = typeof(FixtureHandler).Assembly.GetManifestResourceStream("LearningGatewayRoutes.json")
    ?? throw new InvalidOperationException("Missing gateway manifest.");
using var manifest = await JsonDocument.ParseAsync(manifestStream);
var gatewayRoutes = manifest.RootElement.GetProperty("Routes").EnumerateArray()
    .SelectMany(route => route.GetProperty("UpstreamHttpMethod").EnumerateArray().Select(method =>
        method.GetString() + " " + route.GetProperty("DownstreamPathTemplate").GetString())).ToArray();
var normalizedRoutes = routes.Select(route => route.Replace(":guid}", "}", StringComparison.Ordinal)
    .Replace(":long}", "}", StringComparison.Ordinal)).ToArray();
Check(gatewayRoutes.Length == 61 && gatewayRoutes.ToHashSet(StringComparer.Ordinal).SetEquals(normalizedRoutes), "gateway manifest exact LMS coverage");
Console.WriteLine("Learning boundary fixtures passed.");

static void Check(bool valid, string name)
{
    if (!valid) throw new InvalidOperationException("Learning boundary fixture failed: " + name);
}

static async Task RejectAsync(Func<Task<bool>> action, string name)
{
    try { _ = await action(); }
    catch (LearningDependencyUnavailableException) { return; }
    throw new InvalidOperationException("Learning fixture failed to reject: " + name);
}

internal sealed class FixtureHandler : HttpMessageHandler
{
    internal string Json { get; set; } = """{"allowed":true,"owner":false,"culture":"fa-IR"}""";
    internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    internal string? Path { get; private set; }
    internal string? Bearer { get; private set; }
    internal string? Agent { get; private set; }
    internal string? Language { get; private set; }
    internal string? ServiceToken { get; private set; }
    internal string? VerifiedCountry { get; private set; }
    internal bool RawRegionForwarded { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Path = request.RequestUri?.PathAndQuery;
        Bearer = request.Headers.Authorization?.Parameter;
        Agent = request.Headers.UserAgent.ToString();
        Language = request.Headers.AcceptLanguage.ToString();
        ServiceToken = request.Headers.GetValues(LearningInternalCredential.Header).Single();
        VerifiedCountry = request.Headers.TryGetValues(LearningInternalCredential.VerifiedCountryHeader, out var countries) ? countries.Single() : null;
        RawRegionForwarded = request.Headers.Contains("X-Kian-Edge-Country");
        return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Json, Encoding.UTF8, "application/json") });
    }
}
