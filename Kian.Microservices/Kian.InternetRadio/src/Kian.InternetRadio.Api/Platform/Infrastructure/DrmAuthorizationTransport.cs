#nullable enable
using System.Net;
using System.Net.Http.Headers;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class DrmAuthorizationTransport
{
    public static async Task EnsureAsync(HttpClient client,string? secret,long actor,CancellationToken ct)
    {
        if(actor<=0) throw new DrmVerificationDeniedException();
        if(string.IsNullOrWhiteSpace(secret) || secret.Length>1017 || System.Text.Encoding.UTF8.GetByteCount(secret)<32 ||
            !secret.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '+' or '/' or '='))
            throw new DrmVerificationUnavailableException();
        using var request=new HttpRequestMessage(HttpMethod.Get,$"internal/drm/actors/{actor.ToString(System.Globalization.CultureInfo.InvariantCulture)}/admin");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",secret);
        try
        {
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode==HttpStatusCode.NotFound) throw new DrmVerificationDeniedException();
            if(response.StatusCode!=HttpStatusCode.NoContent) throw new DrmVerificationUnavailableException();
        }
        catch(HttpRequestException) { throw new DrmVerificationUnavailableException(); }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested) { throw new DrmVerificationUnavailableException(); }
    }
}
public sealed class DrmVerificationDeniedException:Exception { }

public sealed class DrmVerificationUnavailableException:Exception { }
