using System.Net;
using System.Net.Http.Headers;

namespace Kian.InternetRadio.Api.Tenancy;

public sealed class CentralSessionValidator(HttpClient client)
{
    public Task<bool> IsValidAsync(string token, string userAgent, CancellationToken ct) =>
        CheckAsync("internal/session/validate", token, userAgent, ct);

    public Task<bool> IsActiveUserAsync(long userId, string token, string userAgent, CancellationToken ct) =>
        userId <= 0 ? Task.FromResult(false) :
        CheckAsync($"internal/users/{userId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/active", token, userAgent, ct);

    private async Task<bool> CheckAsync(string path, string token, string userAgent, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(userAgent))
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.StatusCode == HttpStatusCode.NoContent;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
    }
}
