#nullable enable
using Kian.InternetRadio.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DrmVerificationAuthorization(HttpClient client,IConfiguration config,RadioDbContext radio)
{
    public async Task EnsureAsync(Guid tenant,long actor,CancellationToken ct)
    {
        if(actor<=0 || !await radio.Companies.AsNoTracking().AnyAsync(x=>x.PublicId==tenant && x.IsActive && !x.IsDeleted,ct))
            throw new DrmVerificationDeniedException();
        await DrmAuthorizationTransport.EnsureAsync(client,config["InternalServices:DrmVerification:Token"],actor,ct);
    }
}
