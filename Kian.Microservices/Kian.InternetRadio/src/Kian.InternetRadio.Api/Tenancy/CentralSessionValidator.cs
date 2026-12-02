using System.Net;
using System.Net.Http.Headers;

namespace Kian.InternetRadio.Api.Tenancy;

public sealed class CentralSessionValidator(HttpClient client)
{
    public async Task<bool> IsValidAsync(string token, string userAgent, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "internal/session/validate");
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
