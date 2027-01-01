#nullable enable
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.Learning.Business;

namespace Kian.Learning.Api;

internal sealed class LearningDependencyUnavailableException : Exception
{
    public LearningDependencyUnavailableException() : base("Learning platform access unavailable.") { }
}

internal sealed class LearningServiceCredential(string token)
{
    internal string Token { get; } = token;
}

internal sealed class RemoteLearningAccess(HttpClient client, IHttpContextAccessor accessor, LearningServiceCredential credential) : ILearningAccess
{
    private sealed record CenterDecision(bool? Allowed, bool? Owner, string? Culture);
    public string Culture { get; private set; } = CultureInfo.CurrentUICulture.Name;

    public Task<bool> CanAccessTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken) =>
        CheckAsync(user, $"api/v1/tenants/{tenant:D}/learning/internal/access", cancellationToken);

    public Task<bool> CanManageTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken) =>
        CheckAsync(user, $"api/v1/tenants/{tenant:D}/learning/internal/manage", cancellationToken);

    public Task<bool> IsTenantMemberAsync(ClaimsPrincipal user, Guid tenant, long actor, CancellationToken cancellationToken) =>
        actor <= 0 ? Task.FromResult(false) :
        CheckAsync(user, $"api/v1/tenants/{tenant:D}/learning/internal/members/{actor.ToString(CultureInfo.InvariantCulture)}", cancellationToken);

    public Task<bool> CanRecordMediaProgressAsync(HttpContext http, Guid tenant, Guid center, Guid content, CancellationToken cancellationToken) =>
        CheckAsync(http.User, $"api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}/progress-access",
            cancellationToken, TrustedRegionMiddleware.PlaybackCountry(http, http.RequestServices.GetRequiredService<IConfiguration>()));

    private async Task<bool> CheckAsync(ClaimsPrincipal user, string path, CancellationToken cancellationToken, string? verifiedCountry = null)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        using var response = await SendAsync(path, cancellationToken, verifiedCountry);
        if (Denied(response.StatusCode)) return false;
        if (response.StatusCode != HttpStatusCode.NoContent) throw new LearningDependencyUnavailableException();
        return true;
    }

    public async Task<bool> CanAccessCenterAsync(ClaimsPrincipal user, Guid tenant, Guid center,
        bool requireOwner, CancellationToken cancellationToken)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        using var response = await SendAsync($"api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/access", cancellationToken);
        if (Denied(response.StatusCode)) return false;
        if (response.StatusCode != HttpStatusCode.OK) throw new LearningDependencyUnavailableException();
        CenterDecision? decision;
        try { decision = await response.Content.ReadFromJsonAsync<CenterDecision>(cancellationToken); }
        catch (JsonException) { throw new LearningDependencyUnavailableException(); }
        catch (NotSupportedException) { throw new LearningDependencyUnavailableException(); }
        if (decision is not { Allowed: true, Owner: not null, Culture: not null })
            throw new LearningDependencyUnavailableException();
        var canonical = decision.Culture.Length == 0 ? string.Empty : LocalePolicy.CanonicalCulture(decision.Culture);
        if (canonical is null || canonical.Length > 32) throw new LearningDependencyUnavailableException();
        Culture = canonical;
        var http = accessor.HttpContext;
        if (http is not null && !string.IsNullOrEmpty(Culture))
            http.Response.Headers["X-Kian-Culture"] = Culture;
        return !requireOwner || decision.Owner == true;
    }

    public async Task<bool> ContentMatchesAsync(ClaimsPrincipal user, Guid tenant, Guid center, Guid content,
        string kind, CancellationToken cancellationToken)
    {
        if (user.Identity?.IsAuthenticated != true || kind is not ("Audio" or "Video")) return false;
        using var response = await SendAsync($"api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}?kind={kind}", cancellationToken);
        if (Denied(response.StatusCode)) return false;
        if (response.StatusCode != HttpStatusCode.NoContent) throw new LearningDependencyUnavailableException();
        return true;
    }

    private static bool Denied(HttpStatusCode status) =>
        status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized;

    private async Task<HttpResponseMessage> SendAsync(string path, CancellationToken ct, string? verifiedCountry = null)
    {
        var http = accessor.HttpContext;
        if (http is null || !AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization.ToString(), out var authorization) ||
            !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(authorization.Parameter))
            throw new LearningDependencyUnavailableException();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = authorization;
        if (!LearningInternalCredential.IsValid(credential.Token)) throw new LearningDependencyUnavailableException();
        request.Headers.Add(LearningInternalCredential.Header, credential.Token);
        if (verifiedCountry is not null)
            request.Headers.Add(LearningInternalCredential.VerifiedCountryHeader, verifiedCountry);
        var agent = http.Request.Headers.UserAgent.ToString();
        if (!string.IsNullOrEmpty(agent)) request.Headers.TryAddWithoutValidation("User-Agent", agent);
        var language = http.Request.Headers.AcceptLanguage.ToString();
        if (language.Length is > 0 and <= 1024) request.Headers.TryAddWithoutValidation("Accept-Language", language);
        try { return await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct); }
        catch (HttpRequestException) { throw new LearningDependencyUnavailableException(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new LearningDependencyUnavailableException(); }
    }
}
