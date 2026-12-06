using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Platform;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;

internal static class HttpFixtures
{
    internal static async Task RunAsync(string connection)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct=deadline.Token;
        var radioConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianHttpRadioFixture"}.ConnectionString;
        var tenant=Guid.NewGuid();var other=Guid.NewGuid();var center=Guid.NewGuid();var content=Guid.NewGuid();
        var key=new SymmetricSecurityKey(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        const string issuer="kian-http-fixture";
        var builder=WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["RegionalAccess:TrustedEdge:Enabled"]="false",
            ["RegionalAccess:HlsEnabled"]="true",
            ["Storage:HlsSegmentProxyEnabled"]="true"
        });
        builder.Services.AddDbContext<RadioDbContext>(o=>o.UseSqlServer(radioConnection));
        builder.Services.AddDbContext<LibraryDbContext>(o=>o.UseSqlServer(connection));
        builder.Services.AddScoped<TenantAccess>();
        builder.Services.AddScoped<TenantPermissionService>();
        builder.Services.AddSingleton<TrustedRegionResolver>();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>
        {
            o.MapInboundClaims=false;
            o.TokenValidationParameters=new TokenValidationParameters
            {
                ValidateIssuer=true,ValidIssuer=issuer,ValidateAudience=true,ValidAudience=issuer,
                ValidateLifetime=true,ValidateIssuerSigningKey=true,IssuerSigningKey=key,
                NameClaimType=ClaimTypes.NameIdentifier,RoleClaimType=ClaimTypes.Role,ClockSkew=TimeSpan.Zero
            };
        });
        builder.Services.AddAuthorization();
        builder.Services.AddRateLimiter(o=>o.AddFixedWindowLimiter("tenant-api",l=>
        {l.PermitLimit=100;l.Window=TimeSpan.FromMinutes(1);}));
        await using var app=builder.Build();
        app.UseRouting();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();
        app.UseMiddleware<TrustedRegionMiddleware>();
        var group=app.MapGroup("/api/v1/tenants/{tenant:guid}/library").RequireAuthorization().RequireRateLimiting("tenant-api");
        OnDemandCatalogEndpoints.Map(group);
        RegionalRightsEndpoints.Map(group);
        byte[] version;
        await using(var scope=app.Services.CreateAsyncScope())
        {
            var radio=scope.ServiceProvider.GetRequiredService<RadioDbContext>();
            await radio.Database.EnsureCreatedAsync(ct);
            var company=new Company{PublicId=tenant,Name="Fixture",Description="",Url="",Logo="",IsActive=true};
            var second=new Company{PublicId=other,Name="Other",Description="",Url="",Logo="",IsActive=true};
            radio.Companies.AddRange(company,second);
            radio.VodCenters.Add(new VodCenter{PublicId=center,Company=company,Name="Fixture",Description="",IsActive=true});
            radio.CompanyUsers.AddRange(
                new CompanyUser{PublicId=Guid.NewGuid(),Company=company,UserId=1,Username="owner",TenantRole="Owner",JoinedAtDate=DateTimeOffset.UtcNow},
                new CompanyUser{PublicId=Guid.NewGuid(),Company=company,UserId=2,Username="viewer",TenantRole="Viewer",JoinedAtDate=DateTimeOffset.UtcNow},
                new CompanyUser{PublicId=Guid.NewGuid(),Company=second,UserId=3,Username="other",TenantRole="Owner",JoinedAtDate=DateTimeOffset.UtcNow});
            await radio.SaveChangesAsync(ct);
            var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
            var now=DateTimeOffset.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.LibraryContent(Id,TenantId,Title,Description,Kind,Structure,MediaKind,Language,Status,CreatedUtc)
VALUES({content},{tenant},N'HTTP fixture',N'',N'Program',N'Single',N'Video',N'fa',N'Published',{now})",ct);
            await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.LibraryPublication(Id,TenantId,ContentId,CenterId,StartUtc,Enabled)
VALUES({Guid.NewGuid()},{tenant},{content},{center},{now.AddMinutes(-5)},1)",ct);
            await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.ContentRights(TenantId,ContentId,RightsHolder,LicenseReference,ValidFromUtc,ValidUntilUtc,AllowOnDemand,AllowLinear,AllowAdvertising)
VALUES({tenant},{content},N'Fixture',N'Fixture',{now.AddMinutes(-5)},{now.AddDays(1)},1,0,0)",ct);
            version=await db.Contents.Where(x=>x.TenantId==tenant && x.Id==content).Select(x=>x.RowVersion).SingleAsync(ct);
        }
        await app.StartAsync(ct);
        try
        {
            var address=app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client=new HttpClient{BaseAddress=new Uri(address)};
            string Token(long actor)=>new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer=issuer,Audience=issuer,Expires=DateTime.UtcNow.AddMinutes(5),
                Subject=new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,actor.ToString(System.Globalization.CultureInfo.InvariantCulture))]),
                SigningCredentials=new SigningCredentials(key,SecurityAlgorithms.HmacSha256)
            });
            async Task<HttpResponseMessage> Send(HttpMethod method,string path,long? actor=null,object? body=null,bool spoof=false)
            {
                using var request=new HttpRequestMessage(method,path);
                if(actor.HasValue)request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Token(actor.Value));
                if(body is not null)request.Content=JsonContent.Create(body);
                if(spoof)request.Headers.Add("X-Kian-Edge-Country","DE");
                return await client.SendAsync(request,ct);
            }
            static void Check(bool success,string name)
            {if(!success)throw new InvalidOperationException("HTTP fixture failed: "+name);Console.WriteLine("Passed HTTP: "+name);}
            var catalog=$"/api/v1/tenants/{tenant:D}/library/centers/{center:D}/on-demand";
            var rights=$"/api/v1/tenants/{tenant:D}/library/contents/{content:D}/rights/regions";
            using(var r=await Send(HttpMethod.Get,catalog))Check(r.StatusCode==HttpStatusCode.Unauthorized,"anonymous denied");
            using(var r=await Send(HttpMethod.Get,catalog,3))Check(r.StatusCode==HttpStatusCode.NotFound,"foreign tenant denied");
            using(var r=await Send(HttpMethod.Get,catalog,2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"member catalog");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==1 && r.Headers.CacheControl?.NoStore==true,"catalog isolation and no-store");
            }
            using(var r=await Send(HttpMethod.Get,rights,2))Check(r.StatusCode==HttpStatusCode.NotFound,"viewer rights denied");
            using(var r=await Send(HttpMethod.Get,rights,1))Check(r.StatusCode==HttpStatusCode.OK,"owner rights read");
            using(var r=await Send(HttpMethod.Put,rights,1,new {countries=new[]{"DE"},rowVersion=version}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"published rights cannot be changed");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.ContentRegionalRight VALUES({tenant},{content},'DE')",ct);
            }
            using(var r=await Send(HttpMethod.Get,catalog+"/"+content.ToString("D"),2,spoof:true))
                Check(r.StatusCode==HttpStatusCode.NotFound,"spoofed country denied");
        }
        finally{await app.StopAsync(CancellationToken.None);}
    }
}
