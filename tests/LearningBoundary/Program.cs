#nullable enable
using System.Net;
using System.Security.Claims;
using System.Text;
using Kian.Learning.Api;
using Microsoft.AspNetCore.Http;

var tenant = Guid.NewGuid();
var center = Guid.NewGuid();
var content = Guid.NewGuid();
var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "12")], "fixture"));
var http = new DefaultHttpContext { User = user };
http.Request.Headers.Authorization = "Bearer fixture-token";
http.Request.Headers.UserAgent = "fixture-client";
http.Request.Headers.AcceptLanguage = "fa-IR";
var accessor = new HttpContextAccessor { HttpContext = http };
using var handler = new FixtureHandler();
using var client = new HttpClient(handler) { BaseAddress = new Uri("https://platform.invalid/") };
var access = new RemoteLearningAccess(client, accessor);
var ct = CancellationToken.None;
Check(await access.CanAccessCenterAsync(user, tenant, center, false, ct), "member read");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/access", "tenant and center propagated");
Check(handler.Bearer == "fixture-token" && handler.Agent == "fixture-client" && handler.Language == "fa-IR", "original caller context");
Check(access.Culture == "fa-IR" && http.Response.Headers["X-Kian-Culture"] == "fa-IR", "locale parity");
Check(!await access.CanAccessCenterAsync(user, tenant, center, true, ct), "member cannot write");
handler.Json = """{"allowed":true,"owner":true,"culture":"fa-IR"}""";
Check(await access.CanAccessCenterAsync(user, tenant, center, true, ct), "owner write");
handler.Status = HttpStatusCode.NoContent;
Check(await access.ContentMatchesAsync(user, tenant, center, content, "Video", ct), "media match");
Check(handler.Path == $"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}?kind=Video", "scoped media contract");
Check(!await access.ContentMatchesAsync(user, tenant, center, content, "Offline", ct), "invalid media kind");
handler.Status = HttpStatusCode.NotFound;
Check(!await access.CanAccessCenterAsync(user, tenant, center, false, ct), "access denial");
handler.Status = HttpStatusCode.ServiceUnavailable;
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, true, ct), "dependency unavailable");
handler.Status = HttpStatusCode.OK;
handler.Json = """{"owner":true}""";
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, true, ct), "incomplete decision");
http.Request.Headers.Remove("Authorization");
await RejectAsync(() => access.CanAccessCenterAsync(user, tenant, center, false, ct), "missing bearer");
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

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Path = request.RequestUri?.PathAndQuery;
        Bearer = request.Headers.Authorization?.Parameter;
        Agent = request.Headers.UserAgent.ToString();
        Language = request.Headers.AcceptLanguage.ToString();
        return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Json, Encoding.UTF8, "application/json") });
    }
}
