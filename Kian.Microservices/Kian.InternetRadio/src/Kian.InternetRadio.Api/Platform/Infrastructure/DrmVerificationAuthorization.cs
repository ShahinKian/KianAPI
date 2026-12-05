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
            throw new InvalidOperationException("DRM worker credential unavailable.");
        using var request=new HttpRequestMessage(HttpMethod.Get,$"internal/drm/actors/{actor.ToString(System.Globalization.CultureInfo.InvariantCulture)}/admin");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",secret);
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(response.StatusCode==HttpStatusCode.NotFound) throw new DrmVerificationDeniedException();
        if(response.StatusCode!=HttpStatusCode.NoContent) throw new InvalidOperationException("DRM authorization unavailable.");
    }
}
public sealed class DrmVerificationDeniedException:Exception { }
