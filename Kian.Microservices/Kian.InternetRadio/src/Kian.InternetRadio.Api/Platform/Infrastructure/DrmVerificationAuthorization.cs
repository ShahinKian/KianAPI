#nullable enable
using System.Net;
using System.Net.Http.Headers;
using Kian.InternetRadio.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DrmVerificationAuthorization(HttpClient client,IConfiguration config,RadioDbContext radio)
{
    public async Task EnsureAsync(Guid tenant,long actor,CancellationToken ct)
    {
        if(actor<=0 || !await radio.Companies.AsNoTracking().AnyAsync(x=>x.PublicId==tenant && x.IsActive && !x.IsDeleted,ct))
            throw new DrmVerificationDeniedException();
        var secret=config["InternalServices:DrmVerification:Token"];
        if(string.IsNullOrWhiteSpace(secret) || System.Text.Encoding.UTF8.GetByteCount(secret)<32)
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
