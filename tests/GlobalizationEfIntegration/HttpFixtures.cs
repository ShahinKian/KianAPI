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
using Kian.Learning.Business;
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
    private static void CheckTelemetry()
    {
        if(ClassroomTelemetry.Endpoint("https://collector.example/v1/metrics") is null ||
            ClassroomTelemetry.Endpoint("http://collector.example/v1/metrics") is not null ||
            ClassroomTelemetry.Endpoint("https://user:pass@collector.example/v1/metrics") is not null ||
            ClassroomTelemetry.Endpoint("https://collector.example/v1/metrics?token=x") is not null ||
            ClassroomTelemetry.Endpoint("https://collector.example/v1/traces") is not null)
            throw new InvalidOperationException("Telemetry endpoint validation failed.");
    }
    private static void CheckSnapshotDeletion(string root,Guid tenant,Guid channel,Guid publisher,Guid generation,Guid siblingGeneration)
    {
        var path=LiveRenditionSnapshot.DirectoryFor(root,tenant,channel,publisher,generation)!;
        var sibling=LiveRenditionSnapshot.DirectoryFor(root,tenant,channel,publisher,siblingGeneration)!;
        var segment=Path.Combine(path,"a0_seg000000.ts");
        var unexpected=Path.Combine(path,"unexpected.txt");
        File.WriteAllText(unexpected,"must not delete");
        if(LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,generation) ||
            !File.Exists(unexpected) || !File.Exists(segment))
            throw new InvalidOperationException("Snapshot deletion must refuse unexpected files without partial deletion.");
        File.Delete(unexpected);
        Directory.CreateDirectory(unexpected);
        if(LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,generation) ||
            !Directory.Exists(unexpected) || !File.Exists(segment))
            throw new InvalidOperationException("Snapshot deletion must refuse subdirectories.");
        Directory.Delete(unexpected,false);
        if(LiveRenditionSnapshot.DeleteGeneration("relative",tenant,channel,publisher,generation) ||
            LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,Guid.Empty))
            throw new InvalidOperationException("Invalid generation scope must be refused.");
        if(OperatingSystem.IsLinux())
        {
            var linkGeneration=Guid.NewGuid();
            var link=LiveRenditionSnapshot.DirectoryFor(root,tenant,channel,publisher,linkGeneration)!;
            Directory.CreateSymbolicLink(link,sibling);
            try
            {
                if(LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,linkGeneration) ||
                    !File.Exists(Path.Combine(sibling,"master.m3u8")))
                    throw new InvalidOperationException("Linked generation must not be deleted.");
                var linkedFile=Path.Combine(path,"a0_seg000039.ts");
                File.CreateSymbolicLink(linkedFile,Path.Combine(sibling,"a0_seg000000.ts"));
                try
                {
                    if(LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,generation) || !File.Exists(segment))
                        throw new InvalidOperationException("Linked file must prevent any deletion.");
                }
                finally{File.Delete(linkedFile);}
            }
            finally{Directory.Delete(link,false);}
        }
        if(!LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,generation) ||
            Directory.Exists(path) || !Directory.Exists(root) || !File.Exists(Path.Combine(sibling,"master.m3u8")))
            throw new InvalidOperationException("Only the requested generation may be deleted.");
        if(!LiveRenditionSnapshot.DeleteGeneration(root,tenant,channel,publisher,generation))
            throw new InvalidOperationException("Repeated deletion must be idempotent.");
    }

    internal static async Task RunAsync(string connection)
    {
        CheckTelemetry();
        var rejected=false;
        try
        {
            _=new TrustedRegionResolver(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["RegionalAccess:TrustedEdge:Enabled"]="true",
                ["RegionalAccess:TrustedEdge:Peers:0"]="::ffff:127.0.0.1"
            }).Build());
        }
        catch(InvalidOperationException){rejected=true;}
        if(!rejected)throw new InvalidOperationException("Mapped loopback must not be trusted.");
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
            ["Storage:HlsSegmentProxyEnabled"]="true",
            [LearningInternalCredential.ConfigurationKey]=new string('a',64)
        });
        builder.Services.AddDbContext<RadioDbContext>(o=>o.UseSqlServer(radioConnection));
        builder.Services.AddDbContext<LibraryDbContext>(o=>o.UseSqlServer(connection));
        var mediaConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianMediaFixture"}.ConnectionString;
        builder.Services.AddDbContext<MediaAssetDbContext>(o=>o.UseSqlServer(mediaConnection));
        var commercialConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianCommercialFixture"}.ConnectionString;
        builder.Services.AddDbContext<CommercialDbContext>(o=>o.UseSqlServer(commercialConnection));
        var streamingConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianStreamingFixture"}.ConnectionString;
        builder.Services.AddDbContext<StreamingDbContext>(o=>o.UseSqlServer(streamingConnection));
        var advertisingConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianAdvertisingFixture"}.ConnectionString;
        builder.Services.AddDbContext<AdvertisingDbContext>(o=>o.UseSqlServer(advertisingConnection));
        builder.Services.AddScoped<AdDecisionService>();
        var learningConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianLearningFixture"}.ConnectionString;
        builder.Services.AddDbContext<LearningDbContext>(o=>o.UseSqlServer(learningConnection));
        var portalConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianPortalFixture"}.ConnectionString;
        builder.Services.AddDbContext<PortalDbContext>(o=>o.UseSqlServer(portalConnection));
        var notificationConnection=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection){InitialCatalog="KianNotificationFixture"}.ConnectionString;
        builder.Services.AddDbContext<NotificationDbContext>(o=>o.UseSqlServer(notificationConnection));
        var liveOrigin=new FixtureLiveOrigin();
        builder.Services.AddSingleton<LiveHlsBudget>();
        builder.Services.AddHttpClient("live-hls").ConfigurePrimaryHttpMessageHandler(()=>liveOrigin);
        builder.Services.AddScoped<TenantAccess>();
        builder.Services.AddScoped<ILearningAccess,LocalLearningAccess>();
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
        builder.Services.AddAuthorization(o=>o.AddPolicy("PlatformAdmin",policy=>policy.RequireRole("Admin")));
        builder.Services.AddRateLimiter(o=>o.AddFixedWindowLimiter("tenant-api",l=>
        {// Fixture-only budget: the growing suite executes hundreds of requests in one window.
            l.PermitLimit=1000;l.Window=TimeSpan.FromMinutes(1);}));
        await using var app=builder.Build();
        app.UseMiddleware<TrustedRegionPeerMiddleware>();
        app.UseRouting();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();
        app.UseMiddleware<TrustedRegionMiddleware>();
        var group=app.MapGroup("/api/v1/tenants/{tenant:guid}/library").RequireAuthorization().RequireRateLimiting("tenant-api");
        LibraryEndpoints.Map(app);
        PlaybackEndpoints.Map(app);
        StreamingEndpoints.Map(app);
        LearningEndpoints.Map(app);
        LearningPlatformAccessEndpoints.Map(app);
        AdvertisingEndpoints.Map(app);
        BroadcastEndpoints.Map(app);
        CommercialEndpoints.Map(app);
        PortalEndpoints.Map(app);
        TenantBootstrapEndpoints.Map(app);
        NotificationEndpoints.Map(app);
        ClassroomPresenceEndpoints.MapWebhook(app);
        ClassroomOperationsEndpoints.Map(app);
        MediaTrackEndpoints.Map(app);
        var asset=Guid.NewGuid();var variant=Guid.NewGuid();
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
            var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
            await media.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.MediaAsset(Id,TenantId,ContentId,Name,ContentType,SizeBytes,Status,StorageKey,CreatedUtc,DurationMilliseconds)
VALUES({asset},{tenant},{content},N'fixture',N'video/mp4',100,N'Ready',N'fixture',{now},60000)",ct);
            await media.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.MediaVariant(Id,TenantId,AssetId,Format,ObjectPrefix,ManifestName,SizeBytes,CreatedUtc)
VALUES({variant},{tenant},{asset},N'HLS',N'fixture',N'master.m3u8',100,{now})",ct);
            version=await db.Contents.Where(x=>x.TenantId==tenant && x.Id==content).Select(x=>x.RowVersion).SingleAsync(ct);
        }
        await app.StartAsync(ct);
        try
        {
            var address=app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client=new HttpClient{BaseAddress=new Uri(address)};
            string Token(long actor,bool platformAdmin=false)=>new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer=issuer,Audience=issuer,Expires=DateTime.UtcNow.AddMinutes(5),
                Subject=new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,actor.ToString(System.Globalization.CultureInfo.InvariantCulture))}.Concat(platformAdmin?new[]{new Claim(ClaimTypes.Role,"Admin")}:Array.Empty<Claim>())),
                SigningCredentials=new SigningCredentials(key,SecurityAlgorithms.HmacSha256)
            });
            async Task<HttpResponseMessage> Send(HttpMethod method,string path,long? actor=null,object? body=null,bool spoof=false,bool platformAdmin=false)
            {
                using var request=new HttpRequestMessage(method,path);
                if(actor.HasValue)request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Token(actor.Value,platformAdmin));
                if(body is not null)request.Content=JsonContent.Create(body);
                if(spoof)request.Headers.Add("X-Kian-Edge-Country","DE");
                return await client.SendAsync(request,ct);
            }
            static void Check(bool success,string name)
            {if(!success)throw new InvalidOperationException("HTTP fixture failed: "+name);Console.WriteLine("Passed HTTP: "+name);}
            async Task<HttpResponseMessage> InternalLearning(string path, long actor, string? credential, string? country=null, bool spoof=false)
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,path);
                request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Token(actor));
                if(credential is not null) request.Headers.Add(LearningInternalCredential.Header,credential);
                if(country is not null) request.Headers.Add(LearningInternalCredential.VerifiedCountryHeader,country);
                if(spoof) request.Headers.Add("X-Kian-Edge-Country","DE");
                return await client.SendAsync(request,ct);
            }
            var memberDecision=$"/api/v1/tenants/{tenant:D}/learning/internal/members/2";
            using(var response=await InternalLearning(memberDecision,1,null))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS membership contract denies missing service credential");
            using(var response=await InternalLearning(memberDecision,1,new string('b',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS membership contract denies wrong service credential");
            using(var response=await InternalLearning(memberDecision,3,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS membership contract denies foreign caller");
            using(var response=await InternalLearning(memberDecision,1,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NoContent,"LMS membership contract verifies tenant member");
            using(var response=await InternalLearning($"/api/v1/tenants/{tenant:D}/learning/internal/members/3",1,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS membership contract denies foreign target");
            var manageDecision=$"/api/v1/tenants/{tenant:D}/learning/internal/manage";
            using(var response=await InternalLearning(manageDecision,1,null))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS management denies missing service credential");
            using(var response=await InternalLearning(manageDecision,2,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS management denies viewer");
            using(var response=await InternalLearning(manageDecision,3,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS management denies foreign owner");
            using(var response=await InternalLearning(manageDecision,1,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NoContent,"LMS management verifies tenant owner");
            var progressDecision=$"/api/v1/tenants/{tenant:D}/learning/internal/centers/{center:D}/content/{content:D}/progress-access";
            using(var response=await InternalLearning(progressDecision,2,null))
                Check(response.StatusCode==HttpStatusCode.NotFound,"media progress denies missing service credential");
            using(var response=await InternalLearning(progressDecision,3,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"media progress denies foreign caller");
            using(var response=await InternalLearning(progressDecision,2,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NoContent,"media progress verifies published licensed content");
            using(var response=await InternalLearning(progressDecision,2,new string('a',64),"DE"))
                Check(response.StatusCode==HttpStatusCode.NotFound,"media progress denies asserted region when feature disabled");
            var initialCatalog=$"/api/v1/tenants/{tenant:D}/library/centers/{center:D}/catalog";
            using(var response=await Send(HttpMethod.Get,initialCatalog))
                Check(response.StatusCode==HttpStatusCode.Unauthorized,"frontend catalog requires authentication");
            using(var response=await Send(HttpMethod.Get,initialCatalog,3))
                Check(response.StatusCode==HttpStatusCode.NotFound,"frontend catalog cross-tenant denied");
            using(var response=await Send(HttpMethod.Get,initialCatalog,2))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"frontend licensed catalog");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.EnumerateArray().Any(x=>x.GetProperty("id").GetGuid()==content),"seed content visible to member");
            }
            var operations=$"/api/v1/tenants/{tenant:D}/learning/operations/classroom";
            using(var response=await Send(HttpMethod.Get,operations))
                Check(response.StatusCode==HttpStatusCode.Unauthorized,"operations anonymous denied");
            using(var response=await Send(HttpMethod.Get,operations,1))
                Check(response.StatusCode==HttpStatusCode.Forbidden,"operations requires platform admin");
            using(var response=await Send(HttpMethod.Get,operations,3,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NotFound,"operations foreign admin denied");
            using(var response=await Send(HttpMethod.Get,operations,1,platformAdmin:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"operations authorized tenant admin");
                using var report=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(report.RootElement.GetProperty("contractVersion").GetInt32()==1 &&
                    !report.RootElement.GetProperty("capabilities").GetProperty("capture").GetBoolean() &&
                    !report.RootElement.GetProperty("capabilities").GetProperty("metricsExport").GetBoolean(),"operations contract and safe defaults");
                Check(response.Headers.CacheControl?.NoStore==true &&
                    !report.RootElement.GetProperty("providerRuntimeVerified").GetBoolean() &&
                    report.RootElement.GetProperty("pendingTransfers").GetInt32()==0 &&
                    report.RootElement.GetProperty("alerts").GetArrayLength()==0,"operations explicit unverified health and tenant isolation");
            }
            Check(ClassroomOperationsEndpoints.Alerts(0,0,0,0,null,null).SequenceEqual(new[]{"media-status-unavailable"}),"unavailable media alert");
            Check(ClassroomOperationsEndpoints.Alerts(1,1,1,1,1,1).Length==6,"backlog alert codes");
            var inbox=$"/api/v1/tenants/{tenant:D}/notifications";
            var notificationId=Guid.NewGuid();
            var dispatch=inbox+$"/dispatch/{notificationId:D}";
            var message=new{recipientId=2,title="پیام آزمایشی",body="Fixture notification"};
            using(var response=await Send(HttpMethod.Put,dispatch,2,message))Check(response.StatusCode==HttpStatusCode.Forbidden,"notification dispatch requires admin");
            using(var response=await Send(HttpMethod.Put,dispatch,3,message,platformAdmin:true))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign admin dispatch denied");
            using(var response=await Send(HttpMethod.Put,dispatch,1,new{recipientId=3,title="Foreign",body="Foreign"},platformAdmin:true))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign recipient denied");
            using(var response=await Send(HttpMethod.Put,dispatch,1,message,platformAdmin:true))Check(response.StatusCode==HttpStatusCode.NoContent,"notification dispatched");
            using(var response=await Send(HttpMethod.Put,dispatch,1,message,platformAdmin:true))Check(response.StatusCode==HttpStatusCode.NoContent,"notification retry idempotent");
            using(var response=await Send(HttpMethod.Get,inbox+"/",3,platformAdmin:true))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign admin inbox denied");
            using(var response=await Send(HttpMethod.Get,inbox+"/",1))
            {
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(response.StatusCode==HttpStatusCode.OK&&json.RootElement.GetProperty("items").GetArrayLength()==0,"sender cannot see recipient inbox");
            }
            using(var response=await Send(HttpMethod.Get,inbox+"/",2))
            {
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true&&json.RootElement.GetProperty("unreadCount").GetInt32()==1,"recipient unread inbox");
            }
            using(var response=await Send(HttpMethod.Put,inbox+$"/{notificationId:D}/read",1))Check(response.StatusCode==HttpStatusCode.NotFound,"sender cannot mark recipient read");
            using(var response=await Send(HttpMethod.Put,inbox+$"/{notificationId:D}/read",2))Check(response.StatusCode==HttpStatusCode.NoContent,"recipient marks read");
            using(var response=await Send(HttpMethod.Put,inbox+$"/{notificationId:D}/read",2))Check(response.StatusCode==HttpStatusCode.NoContent,"read retry idempotent");
            using(var response=await Send(HttpMethod.Get,inbox+"/?unreadOnly=true",2))
            {
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(response.StatusCode==HttpStatusCode.OK&&json.RootElement.GetProperty("unreadCount").GetInt32()==0&&json.RootElement.GetProperty("items").GetArrayLength()==0,"read state persisted");
            }
            var portalPath=$"/api/v1/tenants/{tenant:D}/portal";
            var portalInput=new{title="Fixture portal",logoKey="",theme=new{primary="#123456",secondary="url(https://example.com)",customCss="unsafe"},seoDescription="Fixture"};
            using(var response=await Send(HttpMethod.Put,portalPath+"/",2,portalInput))
                Check(response.StatusCode==HttpStatusCode.NotFound,"viewer portal edit denied");
            using(var response=await Send(HttpMethod.Put,portalPath+"/",1,portalInput))
                Check(response.StatusCode==HttpStatusCode.OK,"portal created");
            using(var response=await Send(HttpMethod.Put,portalPath+"/",1,portalInput))
                Check(response.StatusCode==HttpStatusCode.Conflict,"portal update requires version");
            using(var response=await Send(HttpMethod.Get,portalPath+"/",3))
                Check(response.StatusCode==HttpStatusCode.NotFound,"foreign portal read denied");
            using(var response=await Send(HttpMethod.Get,portalPath+"/",1))
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true,"owner portal settings");
            using(var response=await Send(HttpMethod.Put,portalPath+"/pages/home",1,new{title="Home",layout=new[]{new{type="Text",text="Fixture"}},published=true}))
                Check(response.StatusCode==HttpStatusCode.NoContent,"portal page published");
            var portalHost="fixture-"+Guid.NewGuid().ToString("N")+".example.com";
            Guid portalDomainId;
            using(var response=await Send(HttpMethod.Post,portalPath+"/domains",1,new{host=portalHost},platformAdmin:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"portal domain added");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));portalDomainId=json.RootElement.GetProperty("id").GetGuid();
            }
            var bootstrap=$"/api/v1/tenants/{tenant:D}/bootstrap";
            using(var response=await Send(HttpMethod.Get,bootstrap,3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign bootstrap denied");
            using(var response=await Send(HttpMethod.Get,bootstrap,2))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true,"member bootstrap");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var root=json.RootElement;
                Check(root.GetProperty("contractVersion").GetInt32()==1&&!root.GetProperty("roleHints").GetProperty("owner").GetBoolean(),"bootstrap role hints");
                Check(root.GetProperty("modules").GetProperty("learning").GetBoolean()&&root.GetProperty("moduleFlagsAreDeploymentHints").GetBoolean(),"bootstrap deployment hints");
                var theme=root.GetProperty("branding").GetProperty("theme");
                Check(theme.GetProperty("primary").GetString()=="#123456"&&!theme.TryGetProperty("secondary",out _)&&!theme.TryGetProperty("customCss",out _),"safe theme projection");
            }
            var resolvePortal="/api/v1/portal/resolve?host="+portalHost;
            using(var response=await Send(HttpMethod.Get,resolvePortal))
                Check(response.StatusCode==HttpStatusCode.NotFound,"unverified portal hidden");
            using(var response=await Send(HttpMethod.Put,portalPath+$"/domains/{portalDomainId:D}/verified",1,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NoContent,"fixture operator verifies domain");
            using(var response=await Send(HttpMethod.Get,resolvePortal))
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true,"verified published portal resolved");
            using(var response=await Send(HttpMethod.Delete,portalPath+$"/domains/{portalDomainId:D}",1,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NoContent,"domain removed");
            using(var response=await Send(HttpMethod.Get,resolvePortal))
                Check(response.StatusCode==HttpStatusCode.NotFound,"removed domain no longer resolves");
            var adRoot=$"/api/v1/tenants/{tenant:D}/advertising";
            using(var response=await Send(HttpMethod.Get,adRoot+"/advertisers",3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign advertiser catalog denied");
            using(var response=await Send(HttpMethod.Get,adRoot+"/advertisers",2))Check(response.StatusCode==HttpStatusCode.NotFound,"viewer advertiser catalog denied");
            using(var response=await Send(HttpMethod.Get,adRoot+"/advertisers",1))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"owner advertiser catalog");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(response.Headers.CacheControl?.NoStore==true&&json.RootElement.GetProperty("items").ValueKind==JsonValueKind.Array,"advertiser catalog contract");
            }
            using(var response=await Send(HttpMethod.Get,adRoot+"/categories",1))Check(response.StatusCode==HttpStatusCode.OK,"owner category catalog");
            using(var response=await Send(HttpMethod.Get,adRoot+$"/campaigns/{Guid.NewGuid():D}/details",1))Check(response.StatusCode==HttpStatusCode.NotFound,"missing campaign detail denied");
            using(var response=await Send(HttpMethod.Post,adRoot+$"/campaigns/{Guid.NewGuid():D}/deactivate",1))Check(response.StatusCode==HttpStatusCode.NotFound,"missing campaign deactivate denied");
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
            var playback=$"/api/v1/tenants/{tenant:D}/playback";
            var start=playback+$"/centers/{center:D}/contents/{content:D}/sessions";
            async Task<Guid> Start()
            {
                using var r=await Send(HttpMethod.Post,start,2);
                Check(r.StatusCode==HttpStatusCode.OK,"start playback");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                return json.RootElement.GetProperty("id").GetGuid();
            }
            string Session(Guid id)=>playback+$"/sessions/{id:D}";
            var session=await Start();
            using(var r=await Send(HttpMethod.Put,Session(session)+"/heartbeat",1))
                Check(r.StatusCode==HttpStatusCode.NotFound,"other member cannot renew session");
            using(var r=await Send(HttpMethod.Put,Session(session)+"/heartbeat",3))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign tenant cannot renew session");
            using(var r=await Send(HttpMethod.Put,Session(session)+"/heartbeat",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"heartbeat no-store");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("positionSeconds").GetInt32()==0,"heartbeat preserves position");
            }
            using(var r=await Send(HttpMethod.Put,Session(session)+"/progress",2,new {positionSeconds=60}))
                Check(r.StatusCode==HttpStatusCode.BadRequest,"impossible progress rejected");
            using(var r=await Send(HttpMethod.Put,Session(session)+"/progress",2,new {positionSeconds=0}))
                Check(r.StatusCode==HttpStatusCode.OK,"valid progress");
            using(var r=await Send(HttpMethod.Delete,Session(session),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"end playback");
            using(var r=await Send(HttpMethod.Put,Session(session)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"ended session cannot renew");
            var expired=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.PlaybackSessions.Where(x=>x.TenantId==tenant && x.Id==expired)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.ExpiresUtc,DateTimeOffset.UtcNow.AddSeconds(-1)),ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(expired)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"expired session cannot renew");
            var revoked=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Rights.Where(x=>x.TenantId==tenant && x.ContentId==content)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.AllowOnDemand,false),ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(revoked)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"revoked rights cannot renew");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Rights.Where(x=>x.TenantId==tenant && x.ContentId==content)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.AllowOnDemand,true),ct);
            }
            // Close the revoked session before testing the per-user capacity.
            using(var r=await Send(HttpMethod.Delete,Session(revoked),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close revoked session");
            var first=await Start();var secondSession=await Start();var third=await Start();
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.Conflict,"fourth concurrent session rejected");
            using(var r=await Send(HttpMethod.Post,start,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"capacity independent per user");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                using var ended=await Send(HttpMethod.Delete,Session(json.RootElement.GetProperty("id").GetGuid()),1);
                Check(ended.StatusCode==HttpStatusCode.NoContent,"owner session ended");
            }
            var racing=await Task.WhenAll(Send(HttpMethod.Put,Session(first)+"/heartbeat",2),Send(HttpMethod.Delete,Session(first),2));
            try
            {
                Check(racing[1].StatusCode==HttpStatusCode.NoContent,"parallel end succeeds");
                Check(racing[0].StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.Conflict,
                    "parallel heartbeat bounded outcome");
            }
            finally{foreach(var response in racing)response.Dispose();}
            using(var r=await Send(HttpMethod.Put,Session(first)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"parallel end cannot resurrect session");
            var replacement=await Start();
            foreach(var id in new[]{secondSession,third,replacement})
            {
                using var r=await Send(HttpMethod.Delete,Session(id),2);
                Check(r.StatusCode==HttpStatusCode.NoContent,"release playback slot");
            }

            var parallelStarts=await Task.WhenAll(Enumerable.Range(0,6).Select(_=>Send(HttpMethod.Post,start,2)));
            try
            {
                Check(parallelStarts.Count(x=>x.StatusCode==HttpStatusCode.OK)==3,"parallel starts admit exactly three");
                Check(parallelStarts.Count(x=>x.StatusCode==HttpStatusCode.Conflict)==3,"parallel excess rejected without server error");
                foreach(var response in parallelStarts.Where(x=>x.StatusCode==HttpStatusCode.OK))
                {
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    using var ended=await Send(HttpMethod.Delete,Session(json.RootElement.GetProperty("id").GetGuid()),2);
                    Check(ended.StatusCode==HttpStatusCode.NoContent,"parallel session released");
                }
            }
            finally{foreach(var response in parallelStarts)response.Dispose();}
            var protectedSession=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.PlaybackWatermarkPolicy(TenantId,Enabled,OpacityPercent,MoveIntervalSeconds,Revision)
VALUES({tenant},1,30,20,{Guid.NewGuid()})",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(protectedSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.Conflict,"new watermark requires restart");
            using(var r=await Send(HttpMethod.Delete,Session(protectedSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close obsolete protection session");
            var watermarked=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.PlaybackWatermarkPolicy SET Revision={Guid.NewGuid()} WHERE TenantId={tenant}",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(watermarked)+"/progress",2,new {positionSeconds=0}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"watermark revision invalidates progress");
            using(var r=await Send(HttpMethod.Delete,Session(watermarked),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close obsolete watermark");
            var drmSession=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.DrmProtectionPolicy(TenantId,Required,Widevine,PlayReady,FairPlay,Revision,UpdatedUtc,UpdatedBy)
VALUES({tenant},1,1,0,0,{Guid.NewGuid()},{DateTimeOffset.UtcNow},1)",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(drmSession)+"/heartbeat",2))
                Check((int)r.StatusCode==410,"required DRM blocks HLS renewal");
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.Conflict,"required DRM blocks new HLS session");
            using(var r=await Send(HttpMethod.Delete,Session(drmSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close obsolete HLS session");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.DrmProtectionPolicy WHERE TenantId={tenant}",ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.PlaybackWatermarkPolicy WHERE TenantId={tenant}",ct);
            }
            var storageSession=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
                await media.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.TenantStorageRegion(TenantId,Country,UpdatedUtc,ActorId)
VALUES({tenant},'DE',{DateTimeOffset.UtcNow},1)",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(storageSession)+"/heartbeat",2))
                Check((int)r.StatusCode==410,"storage region mismatch blocks renewal");
            using(var r=await Send(HttpMethod.Delete,Session(storageSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close storage mismatch session");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
                await media.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.TenantStorageRegion WHERE TenantId={tenant}",ct);
            }
            var disposalSession=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
                var now=DateTimeOffset.UtcNow;
                await media.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.MediaVariantDisposal(Id,TenantId,AssetId,VariantId,LocationCode,ObjectPrefix,SizeBytes,Status,CreatedUtc,EligibleUtc,CreatedBy)
VALUES({Guid.NewGuid()},{tenant},{asset},{variant},N'primary',N'fixture',100,N'Held',{now},{now.AddDays(7)},1)",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(disposalSession)+"/heartbeat",2))
                Check((int)r.StatusCode==410,"held variant blocks renewal");
            using(var r=await Send(HttpMethod.Delete,Session(disposalSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close held variant session");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
                await media.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.MediaVariantDisposal WHERE TenantId={tenant}",ct);
            }
            // Explicit opt-in; legacy fixtures above continue without subscription enforcement.
            app.Configuration["PlaybackQuota:Enforce"]="true";
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.Forbidden,"missing subscription denied");
            var plan=Guid.NewGuid();var subscription=Guid.NewGuid();var invoice=Guid.NewGuid();
            var commerce=$"/api/v1/tenants/{tenant:D}/commercial";
            using(var response=await Send(HttpMethod.Get,commerce+"/plans",3))
                Check(response.StatusCode==HttpStatusCode.NotFound,"foreign commercial plans denied");
            using(var response=await Send(HttpMethod.Get,commerce+"/plans",1))
                Check(response.StatusCode==HttpStatusCode.OK,"owner commercial plans");
            using(var response=await Send(HttpMethod.Get,commerce+$"/invoices/{Guid.NewGuid():D}/summary",1))
                Check(response.StatusCode==HttpStatusCode.NotFound,"unknown invoice summary denied");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var commercial=scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                var now=DateTimeOffset.UtcNow;
                await commercial.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.ServicePlan VALUES({plan},N'Playback fixture',N'EUR',10,1000,1,2,1)",ct);
                await commercial.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.TenantSubscription VALUES({subscription},{tenant},{plan},{now.AddDays(-1)},{now.AddDays(1)},10,N'EUR',N'Active')",ct);
                await commercial.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.TenantInvoice VALUES({invoice},{tenant},{subscription},10,N'EUR',N'Issued',{now},{now})",ct);
            }
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.Forbidden,"unpaid subscription denied");
            var invoicePath=commerce+$"/invoices/{invoice:D}";
            var intentId=Guid.NewGuid();var intentPath=invoicePath+$"/payment-intents/{intentId:D}";
            var intentInput=new{expectedAmount=10m,expectedCurrency="EUR"};
            using(var response=await Send(HttpMethod.Put,intentPath,1,intentInput,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.ServiceUnavailable,"payment staging disabled by default");
            app.Configuration["Commerce:PaymentIntents:Enabled"]="true";
            using(var response=await Send(HttpMethod.Put,intentPath,1,intentInput,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.OK,"stage payment intent");
            using(var response=await Send(HttpMethod.Put,intentPath,1,intentInput,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.OK,"payment intent replay");
            var manualReference="fixture-"+Guid.NewGuid().ToString("N");
            var partialPayment=new{amount=4m,reference=manualReference};
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payments",1,partialPayment,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.Conflict,"pending intent blocks manual payment");
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payment-intents/expire",1,platformAdmin:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"expiry report");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("cancelledExpiredIntents").GetInt32()==0,"fresh intent retained");
            }
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var commercial=scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                var past=DateTimeOffset.UtcNow.AddHours(-2);
                await commercial.PaymentIntents.Where(x=>x.TenantId==tenant&&x.Id==intentId)
                    .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CreatedUtc,past).SetProperty(x=>x.ExpiresUtc,past.AddMinutes(30)),ct);
            }
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payment-intents/expire",1,platformAdmin:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"expire unassigned intent");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("cancelledExpiredIntents").GetInt32()==1,"expired intent cancelled");
            }
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payments",1,partialPayment,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NoContent,"partial manual payment");
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payments",1,partialPayment,platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NoContent,"manual payment idempotent");
            using(var response=await Send(HttpMethod.Get,invoicePath+"/summary",1))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"invoice balance summary");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("remainingBalance").GetDecimal()==6m&&!json.RootElement.GetProperty("onlineCheckoutAvailable").GetBoolean(),"partial balance and no online checkout");
            }
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payments",1,new{amount=7m,reference=manualReference+"-excess"},platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.BadRequest,"overpayment denied");
            using(var response=await Send(HttpMethod.Post,invoicePath+"/payments",1,new{amount=6m,reference=manualReference+"-final"},platformAdmin:true))
                Check(response.StatusCode==HttpStatusCode.NoContent,"manual payment fully recorded");
            app.Configuration["Commerce:PaymentIntents:Enabled"]="false";
            var paid=await Start();
            Guid paidOther;
            using(var r=await Send(HttpMethod.Post,start,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"paid tenant capacity shared");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                paidOther=json.RootElement.GetProperty("id").GetGuid();
            }
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.Conflict,"tenant capacity across users enforced");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var commercial=scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                await commercial.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ServicePlan SET ConcurrentSessions=1 WHERE Id={plan}",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(paid)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.Conflict,"downgrade blocks excess renewal");
            using(var r=await Send(HttpMethod.Delete,Session(paidOther),1))
                Check(r.StatusCode==HttpStatusCode.NoContent,"tenant capacity released");
            using(var r=await Send(HttpMethod.Put,Session(paid)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.OK,"remaining paid session renews");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var commercial=scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                await commercial.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.TenantSubscription SET EndsUtc={DateTimeOffset.UtcNow.AddMinutes(-1)} WHERE TenantId={tenant} AND Id={subscription}",ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(paid)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.Forbidden,"expired subscription blocks renewal");
            using(var r=await Send(HttpMethod.Delete,Session(paid),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"expired subscription session can close");
            app.Configuration["PlaybackQuota:Enforce"]="false";
            var accessPath=$"/api/v1/tenants/{tenant:D}/library/contents/{content:D}/access";
            var grantPath=accessPath+"/grants/2";
            var preGrant=await Start();
            using(var r=await Send(HttpMethod.Put,accessPath,2,new {mode="GrantRequired"}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer cannot change access policy");
            string policyVersion;
            using(var r=await Send(HttpMethod.Put,accessPath,1,new {mode="GrantRequired"}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"owner enables grants");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                policyVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            using(var r=await Send(HttpMethod.Put,Session(preGrant)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"policy change denies existing ungranted session");
            using(var r=await Send(HttpMethod.Delete,Session(preGrant),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"ungranted session can close");
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"ungranted start denied");
            var grantNow=DateTimeOffset.UtcNow;
            using(var r=await Send(HttpMethod.Put,accessPath+"/grants/3",1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1)}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign grant recipient rejected");
            string grantVersion;
            using(var r=await Send(HttpMethod.Put,grantPath,1,new {startsUtc=grantNow.AddHours(1),endsUtc=grantNow.AddHours(2)}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"scheduled grant created");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                grantVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            using(var r=await Send(HttpMethod.Post,start,2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"scheduled grant cannot play yet");
            using(var r=await Send(HttpMethod.Put,grantPath,1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1),rowVersion=grantVersion}))
                Check(r.StatusCode==HttpStatusCode.OK,"activate grant with current version");
            using(var r=await Send(HttpMethod.Put,grantPath,1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(2),rowVersion=grantVersion}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"stale grant update rejected");
            using(var r=await Send(HttpMethod.Get,accessPath+"/grants?state=Active",1))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"grant inventory no-store");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==1,"active grant inventory");
            }
            using(var r=await Send(HttpMethod.Get,accessPath+"/audit",3))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign audit denied");
            using(var r=await Send(HttpMethod.Get,catalog+"/"+content.ToString("D")+"/my-access",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"personal entitlement no-store");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("access").GetProperty("state").GetString()=="Granted","own active grant visible");
            }
            using(var r=await Send(HttpMethod.Get,catalog,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"owner catalog");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items")[0].GetProperty("access").GetProperty("state").GetString()=="Locked","other user's grant not disclosed");
            }
            using(var r=await Send(HttpMethod.Get,catalog+"/"+content.ToString("D")+"/my-access",3))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign personal access denied");
            using(var r=await Send(HttpMethod.Get,$"/api/v1/tenants/{tenant:D}/library/centers/{center:D}/me/entitlements",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"personal grant inventory");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==1,"only own grant returned");
            }
            var entitled=await Start();
            using(var r=await Send(HttpMethod.Delete,grantPath,1))
                Check(r.StatusCode==HttpStatusCode.NoContent,"revoke grant");
            using(var r=await Send(HttpMethod.Put,Session(entitled)+"/progress",2,new {positionSeconds=0}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"revoked grant denies progress");
            using(var response=await InternalLearning(progressDecision,2,new string('a',64)))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS media decision denies revoked grant");
            using(var r=await Send(HttpMethod.Delete,Session(entitled),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"revoked grant session can close");
            using(var r=await Send(HttpMethod.Put,grantPath,1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1)}))
                Check(r.StatusCode==HttpStatusCode.OK,"grant recreated");
            var expiringGrant=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.ContentAccessGrants.Where(x=>x.TenantId==tenant && x.ContentId==content && x.UserId==2)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.EndsUtc,grantNow.AddSeconds(-1)),ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(expiringGrant)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"expired grant denies renewal");
            using(var r=await Send(HttpMethod.Delete,Session(expiringGrant),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"expired grant session can close");
            using(var r=await Send(HttpMethod.Put,accessPath,1,new {mode="Free",rowVersion=policyVersion}))
                Check(r.StatusCode==HttpStatusCode.OK,"restore free policy");
            using(var r=await Send(HttpMethod.Get,accessPath+"/audit",1))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"audit accessible to owner");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==6,"audit contains successful changes only");
            }
            // Exercise package entitlements independently of the expired direct grant.
            using(var r=await Send(HttpMethod.Get,accessPath,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"read current content policy");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                policyVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            using(var r=await Send(HttpMethod.Put,accessPath,1,new {mode="GrantRequired",rowVersion=policyVersion}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"restrict content for package tests");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                policyVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            var packages=$"/api/v1/tenants/{tenant:D}/library/audience/packages";
            var packageOne=packages+"/"+Guid.NewGuid().ToString("D");
            var packageTwo=packages+"/"+Guid.NewGuid().ToString("D");
            async Task<string> PackageWrite(string path,Guid[] ids,bool enabled=true,string? rowVersion=null)
            {
                using var r=await Send(HttpMethod.Put,path,1,new {name="Fixture package",enabled,contentIds=ids,rowVersion});
                Check(r.StatusCode==HttpStatusCode.OK,"package saved");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                return json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            async Task<string> PackageMember(string path,bool revoked=false,string? rowVersion=null)
            {
                using var r=await Send(HttpMethod.Put,path+"/members/2",1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1),revoked,rowVersion});
                Check(r.StatusCode==HttpStatusCode.OK,"package membership saved");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                return json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            var packageVersion=await PackageWrite(packageOne,[content]);
            var packageVersionTwo=await PackageWrite(packageTwo,[content]);
            using(var r=await Send(HttpMethod.Put,packageOne,2,new {name="Unauthorized",enabled=true,contentIds=new[]{content},rowVersion=packageVersion}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer cannot edit package");
            using(var r=await Send(HttpMethod.Put,packageOne+"/members/3",1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1),revoked=false}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign package member denied");
            var memberVersion=await PackageMember(packageOne);
            var memberVersionTwo=await PackageMember(packageTwo);
            var packageSession=await Start();
            using(var r=await Send(HttpMethod.Get,catalog+"/"+content.ToString("D")+"/my-access",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"package entitlement visible");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("access").GetProperty("state").GetString()=="Package","expired direct grant replaced by active package access");
            }
            using(var r=await Send(HttpMethod.Get,$"/api/v1/tenants/{tenant:D}/library/me/audience-packages",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"own package inventory");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==2,"both memberships visible");
            }
            _=await PackageMember(packageOne,true,memberVersion);
            using(var r=await Send(HttpMethod.Put,Session(packageSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.OK,"overlapping package preserves access");
            using(var r=await Send(HttpMethod.Put,packageOne+"/members/2",1,new {startsUtc=grantNow.AddMinutes(-1),endsUtc=grantNow.AddHours(1),revoked=false,rowVersion=memberVersion}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"stale membership cannot restore access");
            packageVersionTwo=await PackageWrite(packageTwo,[],true,packageVersionTwo);
            using(var r=await Send(HttpMethod.Put,Session(packageSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"content removed from final package denies renewal");
            packageVersionTwo=await PackageWrite(packageTwo,[content],true,packageVersionTwo);
            using(var r=await Send(HttpMethod.Put,Session(packageSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.OK,"restored package content allows renewal");
            packageVersionTwo=await PackageWrite(packageTwo,[content],false,packageVersionTwo);
            using(var r=await Send(HttpMethod.Put,Session(packageSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"disabled package denies renewal");
            packageVersionTwo=await PackageWrite(packageTwo,[content],true,packageVersionTwo);
            // Expiry is derived from the membership window, without sleeping or altering application time.
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.AudiencePackageMemberships.Where(x=>x.TenantId==tenant && x.UserId==2 && !x.Revoked)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.EndsUtc,grantNow.AddSeconds(-1)),ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(packageSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"expired package denies renewal");
            using(var r=await Send(HttpMethod.Delete,Session(packageSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"package session can close");
            using(var r=await Send(HttpMethod.Get,packageOne+"/audit",1))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"package audit no-store");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items").GetArrayLength()==3,"audit only successful create assign revoke");
            }
            using(var r=await Send(HttpMethod.Get,packageOne+"/audit",3))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign package audit denied");
            using(var r=await Send(HttpMethod.Put,accessPath,1,new {mode="Free",rowVersion=policyVersion}))
                Check(r.StatusCode==HttpStatusCode.OK,"restore free policy after package tests");
            var seekSession=await Start();
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/seek",1,new {positionSeconds=45}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"other user cannot seek");
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/seek",2,new {positionSeconds=61}))
                Check(r.StatusCode==HttpStatusCode.BadRequest,"seek outside duration rejected");
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/seek",2,new {positionSeconds=45}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"forward seek accepted");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("creditedPlaybackSeconds").GetInt64()==0,"seek grants no viewing credit");
            }
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.PlaybackSessions.Where(x=>x.TenantId==tenant && x.Id==seekSession)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastSeenUtc,DateTimeOffset.UtcNow.AddSeconds(-5)),ct);
            }
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/progress",2,new {positionSeconds=50}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"progress after seek accepted");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("creditedPlaybackSeconds").GetInt64()==5,"only continuous progress credited");
            }
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/seek",2,new {positionSeconds=10}))
                Check(r.StatusCode==HttpStatusCode.OK,"backward seek accepted");
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/heartbeat",2))
                Check(r.StatusCode==HttpStatusCode.OK,"heartbeat after seek");
            using(var r=await Send(HttpMethod.Get,playback+$"/centers/{center:D}/me/resume/{content:D}?assetId={asset:D}",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"resume endpoint");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("resumeSeconds").GetInt32()==10 &&
                    json.RootElement.GetProperty("creditedPlaybackSeconds").GetInt64()==5,"resume position independent of viewing credit");
            }
            using(var r=await Send(HttpMethod.Put,Session(seekSession)+"/seek",2,new {positionSeconds=0}))
                Check(r.StatusCode==HttpStatusCode.OK,"reset resume to zero");
            using(var r=await Send(HttpMethod.Get,playback+$"/centers/{center:D}/me/resume/{content:D}?assetId={asset:D}",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"zero resume endpoint");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("resumeSeconds").GetInt32()==0,"zero seek supersedes prior position");
            }
            using(var r=await Send(HttpMethod.Delete,Session(seekSession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close seek session");
            var qualitySession=await Start();
            var qualityPath=Session(qualitySession)+"/quality";
            var startupId=Guid.NewGuid();
            var sample=new {events=new[]{new {eventId=startupId,kind="Startup",durationMilliseconds=850}}};
            using(var r=await Send(HttpMethod.Post,qualityPath,1,sample))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign session quality rejected");
            using(var r=await Send(HttpMethod.Post,qualityPath,2,sample))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"quality sample accepted");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("accepted").GetInt32()==1,"quality event stored");
            }
            using(var r=await Send(HttpMethod.Post,qualityPath,2,sample))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"quality retry accepted");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("duplicates").GetInt32()==1 && json.RootElement.GetProperty("accepted").GetInt32()==0,"quality retry deduplicated");
            }
            using(var r=await Send(HttpMethod.Post,qualityPath,2,new {events=new[]{new {eventId=startupId,kind="Startup",durationMilliseconds=900}}}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"quality conflicting replay rejected");
            using(var r=await Send(HttpMethod.Post,qualityPath,2,new {events=new[]{new {eventId=Guid.NewGuid(),kind="Buffering",durationMilliseconds=-1}}}))
                Check(r.StatusCode==HttpStatusCode.BadRequest,"negative buffering rejected");
            var summaryPath=playback+$"/centers/{center:D}/quality/summary";
            using(var r=await Send(HttpMethod.Get,summaryPath,2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer quality summary denied");
            using(var r=await Send(HttpMethod.Get,summaryPath,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"owner quality summary");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items")[0].GetProperty("count").GetInt64()==1,"quality summary excludes duplicates");
            }
            using(var r=await Send(HttpMethod.Post,qualityPath,2,new {events=new object[]{
                new {eventId=Guid.NewGuid(),kind="Buffering",durationMilliseconds=1200},
                new {eventId=Guid.NewGuid(),kind="Error",errorCode="Network"},
                new {eventId=Guid.NewGuid(),kind="Error",errorCode="Timeout"},
                new {eventId=Guid.NewGuid(),kind="Quality",bitrateKbps=4800,height=1080}}}))
                Check(r.StatusCode==HttpStatusCode.OK,"quality diagnostics samples accepted");
            var diagnosticsPath=playback+$"/centers/{center:D}/quality/diagnostics";
            using(var r=await Send(HttpMethod.Get,diagnosticsPath,2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer diagnostics denied");
            using(var r=await Send(HttpMethod.Get,diagnosticsPath,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"owner diagnostics");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                var root=json.RootElement;
                Check(root.GetProperty("reportingSessions").GetInt64()==1 && root.GetProperty("errorSessions").GetInt64()==1,
                    "two errors count as one reporting session");
                Check(root.GetProperty("startup").GetProperty("averageMilliseconds").GetDouble()==850 &&
                    root.GetProperty("buffering").GetProperty("totalMilliseconds").GetInt64()==1200,"diagnostic aggregates");
            }
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.PlaybackQualityEvents.Where(x=>x.TenantId==tenant && x.SessionId==qualitySession && x.EventId==startupId)
                    .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.ReceivedUtc,DateTimeOffset.UtcNow.AddDays(-31)),ct);
                await PlaybackQualityRetention.PurgeBatchAsync(db,DateTimeOffset.UtcNow,30,100,ct);
                Check(await db.PlaybackQualityEvents.AnyAsync(x=>x.TenantId==tenant && x.SessionId==qualitySession && x.EventId==startupId,ct),
                    "retention preserves active session deduplication");
            }
            using(var r=await Send(HttpMethod.Delete,Session(qualitySession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"quality session ended");
            using(var r=await Send(HttpMethod.Post,qualityPath,2,sample))
                Check(r.StatusCode==HttpStatusCode.NotFound,"ended session quality rejected");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await PlaybackQualityRetention.PurgeBatchAsync(db,DateTimeOffset.UtcNow,30,100,ct);
                Check(!await db.PlaybackQualityEvents.AnyAsync(x=>x.TenantId==tenant && x.SessionId==qualitySession && x.EventId==startupId,ct),
                    "retention removes old ended session event");
                Check(await db.PlaybackQualityEvents.CountAsync(x=>x.TenantId==tenant && x.SessionId==qualitySession,ct)==4,
                    "retention preserves recent events");
            }

            var home=catalog+"/discovery/home";
            using(var r=await Send(HttpMethod.Get,home,2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"discovery home");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("video")[0].GetProperty("access").GetProperty("state").GetString()=="Free","discovery access metadata");
            }
            var personal=$"/api/v1/tenants/{tenant:D}/library/centers/{center:D}/me";
            using(var r=await Send(HttpMethod.Put,personal+$"/library/favorites/{content:D}",2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"save favorite");
            using(var r=await Send(HttpMethod.Get,personal+"/library/favorites",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"read favorites");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items")[0].GetProperty("access").GetProperty("state").GetString()=="Free","favorite access metadata");
            }
            var playlist=personal+"/playlists/"+Guid.NewGuid().ToString("D");
            using(var r=await Send(HttpMethod.Put,playlist,2,new {title="Fixture playlist",contentIds=new[]{content},rowVersion=""}))
                Check(r.StatusCode==HttpStatusCode.OK,"create personal playlist");
            using(var r=await Send(HttpMethod.Get,playlist,2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"read personal playlist");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("items")[0].GetProperty("access").GetProperty("state").GetString()=="Free","playlist access metadata");
            }
            using(var r=await Send(HttpMethod.Get,playlist,1))
                Check(r.StatusCode==HttpStatusCode.NotFound,"other member playlist denied");
            var deliverySession=await Start();
            var tracksPath=$"/api/v1/tenants/{tenant:D}/media-assets/{asset:D}/tracks?sessionId={deliverySession:D}";
            using(var r=await Send(HttpMethod.Get,tracksPath,2))
                Check(r.StatusCode==HttpStatusCode.OK,"authorized track metadata");
            app.Configuration["PlaybackQuota:Enforce"]="true";
            using(var r=await Send(HttpMethod.Get,tracksPath,2))
                Check(r.StatusCode==HttpStatusCode.NotFound,"expired tenant subscription denies track delivery");
            app.Configuration["PlaybackQuota:Enforce"]="false";
            using(var r=await Send(HttpMethod.Delete,Session(deliverySession),2))
                Check(r.StatusCode==HttpStatusCode.NoContent,"close delivery test session");
            var streaming=$"/api/v1/tenants/{tenant:D}/streaming";
            var createChannel=streaming+$"/centers/{center:D}/channels";
            var channelInput=new {title="Live radio",description="",mediaKind="Audio",timeZoneId="UTC",posterKey="",enabled=true,
                allowAds=false,dvrSeconds=0,recordingEnabled=false,catchupEnabled=false,maxConcurrentViewers=100};
            using(var r=await Send(HttpMethod.Post,createChannel,2,channelInput))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer cannot create channel");
            Guid liveChannelId;string channelVersion;
            using(var r=await Send(HttpMethod.Post,createChannel,1,channelInput))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"owner creates live channel");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                liveChannelId=json.RootElement.GetProperty("id").GetGuid();channelVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            var broadcast=$"/api/v1/tenants/{tenant:D}/broadcast";
            var plans=broadcast+$"/channels/{liveChannelId:D}/plans";
            var broadcastDate=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
            Guid draftPlan;
            using(var response=await Send(HttpMethod.Post,plans,3,new{broadcastDate}))
                Check(response.StatusCode==HttpStatusCode.NotFound,"foreign broadcast creation denied");
            using(var response=await Send(HttpMethod.Post,plans,1,new{broadcastDate}))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"broadcast draft created");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));draftPlan=json.RootElement.GetProperty("id").GetGuid();
            }
            var validatePlan=broadcast+$"/plans/{draftPlan:D}/validate";
            using(var response=await Send(HttpMethod.Post,validatePlan,3))
                Check(response.StatusCode==HttpStatusCode.NotFound,"foreign broadcast validation denied");
            using(var response=await Send(HttpMethod.Post,validatePlan,1))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"draft validation report");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(!json.RootElement.GetProperty("valid").GetBoolean()&&!json.RootElement.GetProperty("runtimeVerified").GetBoolean(),"empty plan invalid and runtime unverified");
            }
            var manageChannel=streaming+$"/channels/{liveChannelId:D}/manage";
            using(var r=await Send(HttpMethod.Get,manageChannel,3))
                Check(r.StatusCode==HttpStatusCode.NotFound,"foreign channel management denied");
            var sourceId=Guid.NewGuid();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
                db.LiveSourceRows.Add(new LiveSource{Id=sourceId,ChannelId=liveChannelId,Protocol="RTMP",EndpointRef="fixture",Enabled=true});
                await db.SaveChangesAsync(ct);
            }
            var credentialPath=streaming+$"/channels/{liveChannelId:D}/sources/{sourceId:D}/credential";
            using(var r=await Send(HttpMethod.Post,credentialPath,2,new {validDays=7}))
                Check(r.StatusCode==HttpStatusCode.NotFound,"viewer cannot issue stream key");
            string streamKey;string credentialVersion;
            using(var r=await Send(HttpMethod.Post,credentialPath,1,new {validDays=7}))
            {
                Check(r.StatusCode==HttpStatusCode.OK && r.Headers.CacheControl?.NoStore==true,"owner issues stream key");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                streamKey=json.RootElement.GetProperty("streamKey").GetString()!;
                credentialVersion=json.RootElement.GetProperty("rowVersion").GetString()!;
            }
            using(var r=await Send(HttpMethod.Get,credentialPath,1))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"credential metadata available");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(!json.RootElement.TryGetProperty("streamKey",out _) && !json.RootElement.TryGetProperty("digest",out _),"secret never returned by metadata");
            }
            using(var r=await Send(HttpMethod.Post,credentialPath,1,new {validDays=7}))
                Check(r.StatusCode==HttpStatusCode.Conflict,"rotation requires version");
            string rotatedKey;
            using(var r=await Send(HttpMethod.Post,credentialPath,1,new {validDays=7,rowVersion=credentialVersion}))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"stream key rotated");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                rotatedKey=json.RootElement.GetProperty("streamKey").GetString()!;
            }
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
                Check(!await LiveIngestManagement.VerifyAsync(db,tenant,liveChannelId,sourceId,streamKey,DateTimeOffset.UtcNow,ct),"old key rejected");
                Check(await LiveIngestManagement.VerifyAsync(db,tenant,liveChannelId,sourceId,rotatedKey,DateTimeOffset.UtcNow,ct),"new key accepted");
                Check(!await LiveIngestManagement.VerifyAsync(db,other,liveChannelId,sourceId,rotatedKey,DateTimeOffset.UtcNow,ct),"cross tenant key rejected");
            }
            Guid publisherLease;
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
                ILiveStreamingEngine engine=new LiveStreamingEngine(db);
                var lease=await engine.AdmitAsync(tenant,liveChannelId,sourceId,1,rotatedKey,ct);
                Check(lease.HasValue,"valid publisher admitted");publisherLease=lease!.Value;
                Check((await engine.AdmitAsync(tenant,liveChannelId,sourceId,1,rotatedKey,ct)) is null,"second publisher denied");
                db.ChangeTracker.Clear();
                Check(await engine.RenewAsync(tenant,liveChannelId,publisherLease,1,ct),"publisher renews");
                Check(!await engine.RenewAsync(tenant,liveChannelId,publisherLease,2,ct),"other engine cannot renew");
            }
            using(var r=await Send(HttpMethod.Delete,credentialPath,1))
                Check(r.StatusCode==HttpStatusCode.NoContent,"stream key revoked");
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
                Check(!await LiveIngestManagement.VerifyAsync(db,tenant,liveChannelId,sourceId,rotatedKey,DateTimeOffset.UtcNow,ct),"revoked key rejected");
                var engine=new LiveStreamingEngine(db);
                Check(!await engine.RenewAsync(tenant,liveChannelId,publisherLease,1,ct),"revoked publisher cannot renew");
                Check(await engine.EndAsync(tenant,liveChannelId,publisherLease,1,ct),"publisher cleanup");
            }
            // MediaMTX callback remains closed unless explicitly enabled and authenticated.
            var callback="/internal/live/mediamtx/auth";
            var mtxPath=$"live/{tenant:N}/{liveChannelId:N}/{sourceId:N}";
            var mtxSecret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            app.Configuration["LiveStreaming:MediaMtx:CallbackSecret"]=mtxSecret;
            app.Configuration["LiveStreaming:MediaMtx:ActorId"]="1";
            using(var response=await Send(HttpMethod.Post,callback,1,new {user="publisher",password=rotatedKey,action="publish",path=mtxPath,protocol="rtmp"}))
                Check(response.StatusCode==HttpStatusCode.NotFound,"disabled callback denied");
            app.Configuration["LiveStreaming:MediaMtx:Enabled"]="true";
            using(var response=await Send(HttpMethod.Post,callback,1,new {user="publisher",password=rotatedKey,action="publish",path=mtxPath,protocol="rtmp"}))
                Check(response.StatusCode==HttpStatusCode.NotFound,"callback without engine secret denied");
            Check(MediaMtxAuthEndpoints.ParsePath(mtxPath,out var parsedTenant,out var parsedChannel,out var parsedSource) &&
                parsedTenant==tenant && parsedChannel==liveChannelId && parsedSource==sourceId,"canonical media path");
            Check(!MediaMtxAuthEndpoints.ParsePath(mtxPath+"/extra",out _,out _,out _),"unexpected path rejected");
            string pilotKey;
            using(var response=await Send(HttpMethod.Post,credentialPath,1,new {validDays=7}))
            {
                Check(response.StatusCode==HttpStatusCode.OK,"issue pilot key");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                pilotKey=json.RootElement.GetProperty("streamKey").GetString()!;
            }
            // Direct service verifies binding to the engine connection and prevents unsafe heartbeat extension.
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
                var engine=new LiveStreamingEngine(db);
                var connectionId=Guid.NewGuid();
                var pilotLease=await engine.AdmitAsync(tenant,liveChannelId,sourceId,1,pilotKey,ct,connectionId);
                Check(pilotLease.HasValue,"pilot connection admitted");
                db.ChangeTracker.Clear();
                Check(await db.LivePublisherLeases.AnyAsync(x=>x.Id==pilotLease.Value && x.ConnectionId==connectionId,ct),"connection identity persisted");
                Check(!await engine.RenewAsync(tenant,liveChannelId,pilotLease.Value,1,ct),"fixed engine expiry cannot be extended via SQL heartbeat");
                Check(!await LiveRuntimeEndpoints.ReadyLeases(db,tenant,DateTimeOffset.UtcNow).AnyAsync(x=>x.ChannelId==liveChannelId,ct),"lease alone not online");
                await db.LivePublisherLeases.Where(x=>x.Id==pilotLease.Value).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                Check(await LiveRuntimeEndpoints.ReadyLeases(db,tenant,DateTimeOffset.UtcNow).AnyAsync(x=>x.ChannelId==liveChannelId,ct),"fresh observation online");
                using(var runtimeResponse=await Send(HttpMethod.Get,streaming+$"/channels/{liveChannelId:D}/runtime",2))
                {
                    Check(runtimeResponse.StatusCode==HttpStatusCode.OK,"member runtime");
                    using var runtimeJson=JsonDocument.Parse(await runtimeResponse.Content.ReadAsStringAsync(ct));
                    Check(runtimeJson.RootElement.GetProperty("status").GetString()=="Online" && !runtimeJson.RootElement.GetProperty("deliveryAvailable").GetBoolean(),"runtime not delivery authorization");
                }
                var encoderAdmission=new LiveTranscodingAdmission(db);
                var encoderWorker=Guid.NewGuid();
                var encoderLease=await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,encoderWorker,3,4,3,ct);
                Check(encoderLease.HasValue,"distributed encoder admission");
                Check(await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,Guid.NewGuid(),1,4,3,ct) is null,"duplicate publisher encoder denied");
                Check(await encoderAdmission.IsCurrentAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,ct,sourceId),"encoder lease current");
                Check(!await encoderAdmission.IsCurrentAsync(other,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,ct),"foreign encoder lease denied");
                Check(!await encoderAdmission.IsCurrentAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,ct,Guid.NewGuid()),"foreign source denied");
                Check(await encoderAdmission.RenewAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,Guid.NewGuid(),sourceId,ct) is null,"foreign encoder renewal denied");
                Check(await encoderAdmission.RenewAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,Guid.NewGuid(),ct) is null,"foreign source renewal denied");
                var renewedEncoder=await encoderAdmission.RenewAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,sourceId,ct);
                Check(renewedEncoder.HasValue,"current encoder renewal");
                var statusPath=streaming+$"/channels/{liveChannelId:D}/transcoding/status";
                using(var encoderResponse=await Send(HttpMethod.Get,statusPath,1))
                {
                    Check(encoderResponse.StatusCode==HttpStatusCode.OK,"owner encoder status");
                    using var statusJson=JsonDocument.Parse(await encoderResponse.Content.ReadAsStringAsync(ct));
                    Check(statusJson.RootElement.GetProperty("status").GetString()=="Reserved" && !statusJson.RootElement.GetProperty("executionAvailable").GetBoolean(),"reservation is not execution");
                }
                using(var encoderResponse=await Send(HttpMethod.Get,statusPath,3))
                    Check(encoderResponse.StatusCode==HttpStatusCode.NotFound,"foreign encoder status denied");
                Check(!await encoderAdmission.ReleaseAsync(tenant,encoderLease.Value,Guid.NewGuid(),ct),"foreign worker release denied");
                Check(await encoderAdmission.RelayDeadlineAsync(tenant,liveChannelId,sourceId,encoderLease.Value,encoderWorker,ct) is not null,"relay deadline bound to encoder reservation");
                Check(await encoderAdmission.RelayDeadlineAsync(tenant,liveChannelId,sourceId,encoderLease.Value,Guid.NewGuid(),ct) is null,"foreign relay worker denied");
                Check(await encoderAdmission.RelayDeadlineAsync(other,liveChannelId,sourceId,encoderLease.Value,encoderWorker,ct) is null,"foreign relay tenant denied");
                Check(await encoderAdmission.RelayDeadlineAsync(tenant,liveChannelId,Guid.NewGuid(),encoderLease.Value,encoderWorker,ct) is null,"foreign relay source denied");
                Check(await encoderAdmission.ReleaseAsync(tenant,encoderLease.Value,encoderWorker,ct),"encoder lease released");
                var staleWorker=Guid.NewGuid();
                var staleClaim=await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,staleWorker,1,4,3,ct);
                Check(staleClaim.HasValue,"stale completion fixture claim");
                await db.LiveTranscodingLeases.Where(x=>x.Id==staleClaim.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StartedUtc,DateTimeOffset.UtcNow.AddSeconds(-20))
                    .SetProperty(x=>x.ExpiresUtc,DateTimeOffset.UtcNow.AddSeconds(-1)),ct);
                Check(!await encoderAdmission.ReleaseAsync(tenant,staleClaim.Value,staleWorker,ct,"Completed"),"expired worker cannot complete");
                Check(await db.LiveTranscodingLeases.AsNoTracking().AnyAsync(x=>x.Id==staleClaim.Value && x.EndReason=="LeaseLost",ct),"expired completion recorded as lease lost");

                Check(await encoderAdmission.RelayDeadlineAsync(tenant,liveChannelId,sourceId,encoderLease.Value,encoderWorker,ct) is null,"released relay denied");
                Check(!await encoderAdmission.IsCurrentAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,ct),"released encoder lease invalid");
                Check(await encoderAdmission.RenewAsync(tenant,liveChannelId,pilotLease.Value,encoderLease.Value,encoderWorker,sourceId,ct) is null,"released encoder cannot renew");
                var replacementEncoder=Guid.NewGuid();
                var replacementLease=await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,replacementEncoder,3,4,3,ct);
                Check(replacementLease.HasValue,"replacement encoder capacity recovered");
                Check(await encoderAdmission.ReleaseAsync(tenant,replacementLease.Value,replacementEncoder,ct,"Failed"),"replacement failure recorded");
                Check(await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,Guid.NewGuid(),2,4,3,ct,60) is null,"unbounded transport window rejected");
                var rollingWorker=Guid.NewGuid();
                var rollingLease=await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,rollingWorker,2,4,3,ct,25);
                Check(rollingLease.HasValue,"bounded rolling reservation");
                var rollingDeadline=await encoderAdmission.RelayDeadlineAsync(tenant,liveChannelId,sourceId,rollingLease.Value,rollingWorker,ct);
                var publisherDeadline=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.Id==pilotLease.Value).Select(x=>x.ExpiresUtc).SingleAsync(ct);
                Check(rollingDeadline.HasValue && rollingDeadline.Value<=publisherDeadline && rollingDeadline.Value<=DateTimeOffset.UtcNow.AddSeconds(25),"rolling deadline bounded by publisher");
                Check(await encoderAdmission.ReleaseAsync(tenant,rollingLease.Value,rollingWorker,ct),"rolling reservation released");

                using(var output=LiveRenditionOutput.Create(Guid.NewGuid()))
                {
                    var outputPath=output.DirectoryPath;
                    var outputArgs=LiveRenditionOutput.Arguments(tenant,liveChannelId,sourceId,Guid.NewGuid(),encoderWorker,new string('a',64));
                    Check(outputArgs.Contains("64k") && outputArgs.Contains("128k") && outputArgs.Contains("a%v_index.m3u8"),"bounded audio ladder arguments");
                    Check(!output.Validate(),"missing output rejected");
                    File.WriteAllText(Path.Combine(outputPath,"master.m3u8"),"#EXTM3U\nhttps://evil.invalid/index.m3u8\n");
                    Check(!output.Validate(),"external output playlist rejected");
                    File.WriteAllText(Path.Combine(outputPath,"master.m3u8"),"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=80000\na0_index.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=160000\na1_index.m3u8\n");
                    for(var rendition=0;rendition<2;rendition++)
                    {
                        var manifest="#EXTM3U\n#EXT-X-TARGETDURATION:1\n";
                        for(var segmentIndex=0;segmentIndex<3;segmentIndex++)
                        {
                            var segmentName=$"a{rendition}_seg{segmentIndex:D6}.ts";
                            manifest+="#EXTINF:1,\n"+segmentName+"\n";
                            File.WriteAllBytes(Path.Combine(outputPath,segmentName),[1,2,3]);
                        }
                        File.WriteAllText(Path.Combine(outputPath,$"a{rendition}_index.m3u8"),manifest+"#EXT-X-ENDLIST\n");
                    }
                    Check(output.Validate(),"private output manifest graph validated");
                    var snapshotRoot=Path.Combine(Path.GetTempPath(),"kian-snapshot-fixture-"+Guid.NewGuid().ToString("N"));
                    try
                    {
                        var snapshotGeneration=Guid.NewGuid();
                        var target=LiveRenditionSnapshot.DirectoryFor(snapshotRoot,tenant,liveChannelId,pilotLease.Value,snapshotGeneration)!;
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        Check(await LiveRenditionSnapshot.PublishAsync(output,snapshotRoot,tenant,liveChannelId,pilotLease.Value,snapshotGeneration,false,ct),"atomic private snapshot publication");
                        Check(!await LiveRenditionSnapshot.PublishAsync(output,snapshotRoot,tenant,liveChannelId,pilotLease.Value,snapshotGeneration,false,ct),"snapshot cannot overwrite generation");
                        Check(await LiveRenditionSnapshot.ReadAsync(target,"a0_seg000000.ts",ct) is {Length:3},"private segment read");
                        Check(await LiveRenditionSnapshot.ReadAsync(target,"../master.m3u8",ct) is null,"snapshot traversal rejected");
                        Check(await LiveRenditionSnapshot.ReadAsync(target,"a0_seg000000.ts\n",ct) is null,"snapshot control character rejected");
                        var provisionedGeneration=Guid.NewGuid();
                        var provisioned=LiveRenditionSnapshot.Provision(snapshotRoot,tenant,liveChannelId,pilotLease.Value,provisionedGeneration);
                        Check(provisioned is not null,"private generation parent provisioned");
                        Check(await LiveRenditionSnapshot.PublishAsync(output,snapshotRoot,tenant,liveChannelId,pilotLease.Value,provisionedGeneration,false,ct),"provisioned publication");
                        Check(LiveRenditionSnapshot.DirectoryFor("relative",tenant,liveChannelId,pilotLease.Value,Guid.NewGuid()) is null,"relative snapshot root rejected");
                        Check(!await LiveRenditionSnapshot.PublishAsync(output,"relative",tenant,liveChannelId,pilotLease.Value,Guid.NewGuid(),false,ct),"relative publication root rejected");
                        Check(!await LiveRenditionSnapshot.PublishAsync(output,snapshotRoot,tenant,liveChannelId,pilotLease.Value,Guid.Empty,false,ct),"empty publication generation rejected");
                        CheckSnapshotDeletion(snapshotRoot,tenant,liveChannelId,pilotLease.Value,snapshotGeneration,provisionedGeneration);
                    }
                    finally{if(Directory.Exists(snapshotRoot))Directory.Delete(snapshotRoot,true);}

                    Check(output.Validate(true),"rolling window with three segments accepted");
                    File.WriteAllBytes(Path.Combine(outputPath,"a0_seg000003.ts"),[1,2,3]);
                    Check(!output.Validate(true),"unreferenced future segment rejected");
                    File.Delete(Path.Combine(outputPath,"a0_seg000003.ts"));
                    var rollingArgs=LiveRenditionOutput.Arguments(tenant,liveChannelId,sourceId,Guid.NewGuid(),encoderWorker,new string('a',64),true);
                    Check(rollingArgs.Contains("temp_file+independent_segments+delete_segments") && rollingArgs.Contains("-hls_delete_threshold"),"rolling segment retention arguments");
                    File.WriteAllText(Path.Combine(outputPath,"unexpected.txt"),"invalid");
                    Check(!output.Validate(),"unexpected output rejected");
                }
                var inspected=LiveVideoProbe.Parse("""{"streams":[{"codec_type":"video","width":1280,"height":720},{"codec_type":"audio"}]}""");
                Check(inspected.Count==2 && LiveTranscodingWorker.Cost(inspected)<=LiveVideoProbe.MaximumUnits,"video probe bounded ladder");
                Check(LiveVideoProbe.Parse("""{"streams":[{"codec_type":"video","width":3840,"height":2160},{"codec_type":"audio"}]}""").Count==0,"oversized video source rejected");
                Check(LiveVideoProbe.Parse("""{"streams":[{"codec_type":"video","width":1280,"height":720}]}""").Count==0,"missing audio rejected");
                var videoArgs=LiveVideoProbe.Arguments(tenant,liveChannelId,sourceId,Guid.NewGuid(),encoderWorker,new string('a',64),inspected);
                Check(videoArgs.Contains("v:0,a:0 v:1,a:1") && videoArgs.Contains("v%v_index.m3u8"),"video HLS graph arguments");
                var audioProfiles=LiveTranscodingProfiles.Select("Audio",null,null,720,3);
                var worker=new LiveTranscodingWorker(4,3);
                using(var reservation=worker.TryReserve(tenant,3))
                {
                    Check(reservation is not null,"live worker admission");
                    Check(worker.TryReserve(tenant,1) is null,"tenant encoder budget");
                    using var otherReservation=worker.TryReserve(other,1);
                    Check(otherReservation is not null && worker.TryReserve(other,1) is null,"aggregate encoder budget");
                }
                using(var recovered=worker.TryReserve(tenant,3))
                    Check(recovered is not null,"encoder capacity released");
                var encoderArgs=LiveTranscodingWorker.Arguments(tenant,liveChannelId,sourceId,audioProfiles[0]);
                Check(encoderArgs.Contains("-vn") && encoderArgs.Contains("64k") &&
                    encoderArgs.Contains($"rtmp://127.0.0.1:1935/live/{tenant:N}/{liveChannelId:N}/{sourceId:N}"),"scoped audio encoder arguments");

                Check(audioProfiles.Count==3 && audioProfiles.All(x=>x.VideoKbps==0 && x.Width is null),"audio-only live ladder");
                var videoProfiles=LiveTranscodingProfiles.Select("Video",1920,1080,720,3);
                Check(videoProfiles.Count==3 && videoProfiles.All(x=>x.Height<=720 && x.Width<=1920),"bounded video ladder");
                var smallProfiles=LiveTranscodingProfiles.Select("Video",320,240,720,3);
                Check(smallProfiles.Count==1 && smallProfiles[0].Width<=320 && smallProfiles[0].Height<=240,"no live upscale");
                var profilePath=streaming+$"/channels/{liveChannelId:D}/transcoding/profiles";
                using(var profileResponse=await Send(HttpMethod.Get,profilePath,1))
                {
                    Check(profileResponse.StatusCode==HttpStatusCode.OK,"owner live profile preview");
                    using var profileJson=JsonDocument.Parse(await profileResponse.Content.ReadAsStringAsync(ct));
                    Check(!profileJson.RootElement.GetProperty("executionAvailable").GetBoolean(),"no live encoder execution claim");
                }
                using(var profileResponse=await Send(HttpMethod.Get,profilePath,3))
                    Check(profileResponse.StatusCode==HttpStatusCode.NotFound,"foreign live profile preview denied");
                var learning=$"/api/v1/tenants/{tenant:D}/learning";
                Guid courseId,moduleId,lessonId;byte[] courseVersion;
                using(var response=await Send(HttpMethod.Post,learning+$"/centers/{center:D}/courses",2,new{title="Course",description="",culture="en"}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"viewer cannot create course");
                using(var response=await Send(HttpMethod.Post,learning+$"/centers/{center:D}/courses",1,new{title="Course",description="",culture="en"}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner creates course");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    courseId=json.RootElement.GetProperty("id").GetGuid();courseVersion=json.RootElement.GetProperty("rowVersion").GetBytesFromBase64();
                }
                var coursePath=learning+$"/courses/{courseId:D}";
                using(var response=await Send(HttpMethod.Get,coursePath,2))Check(response.StatusCode==HttpStatusCode.NotFound,"draft hidden");
                using(var response=await Send(HttpMethod.Put,coursePath+"/translations/fa",1,new{title="دوره",description="",rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"course translation");
                using(var response=await Send(HttpMethod.Post,coursePath+"/modules",1,new{title="Module",position=1}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"course module");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));moduleId=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Post,coursePath+$"/modules/{moduleId:D}/lessons",1,new{title="Offline",kind="Offline",contentId=(Guid?)null,position=1}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"offline lesson");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));lessonId=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Put,coursePath+$"/modules/{moduleId:D}/translations/fa",1,new{title="فصل",rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"module translation");
                using(var response=await Send(HttpMethod.Put,coursePath+$"/lessons/{lessonId:D}/translations/fa",1,new{title="درس",rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"lesson translation");
                using(var response=await Send(HttpMethod.Put,coursePath+"/instructors/3",1,new{role="Instructor",displayName="Foreign"}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign instructor denied");
                using(var response=await Send(HttpMethod.Put,coursePath+"/instructors/2",1,new{role="Instructor",displayName="Fixture instructor"}))
                    Check(response.StatusCode==HttpStatusCode.OK,"course instructor assigned");
                using(var response=await Send(HttpMethod.Put,coursePath+$"/prerequisites/{courseId:D}",1))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"self prerequisite denied");
                using(var response=await Send(HttpMethod.Put,coursePath+$"/lessons/{lessonId:D}/release",1,new{delayDays=0}))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"lesson release configured");
                using(var response=await Send(HttpMethod.Put,coursePath+"/status",1,new{status="Published",rowVersion=courseVersion}))
                    Check(response.StatusCode==HttpStatusCode.OK,"publish course");
                app.Configuration["Learning:Commerce:Enabled"]="true";
                using(var response=await Send(HttpMethod.Put,coursePath+"/offers/EUR",1,new{amount=25m,accessDays=30,enabled=true,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"course offer configured");
                var orderId=Guid.NewGuid();
                var purchasePath=coursePath+$"/orders/{orderId:D}";
                using(var response=await Send(HttpMethod.Put,purchasePath,2,new{currency="EUR",expectedAmount=1m,expectedAccessDays=30}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"course price tampering denied");
                using(var response=await Send(HttpMethod.Put,purchasePath,2,new{currency="EUR",expectedAmount=25m,expectedAccessDays=30}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"paid course pending order");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("status").GetString()=="Pending","no enrollment before confirmation");
                }
                using(var response=await Send(HttpMethod.Put,purchasePath,2,new{currency="EUR",expectedAmount=25m,expectedAccessDays=30}))
                    Check(response.StatusCode==HttpStatusCode.OK,"idempotent course order");
                using(var response=await Send(HttpMethod.Delete,learning+$"/orders/{orderId:D}",3))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign order cancellation denied");
                using(var response=await Send(HttpMethod.Delete,learning+$"/orders/{orderId:D}",2))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"buyer cancels pending order");
                var progressPath=coursePath+$"/lessons/{lessonId:D}/progress";
                using(var response=await Send(HttpMethod.Put,progressPath,2,new{percent=100}))Check(response.StatusCode==HttpStatusCode.NotFound,"unenrolled progress denied");
                var enrollment=new{startsUtc=DateTimeOffset.UtcNow.AddMinutes(-1),endsUtc=DateTimeOffset.UtcNow.AddDays(1),rowVersion=(byte[]?)null};
                using(var response=await Send(HttpMethod.Put,coursePath+"/enrollments/3",1,enrollment))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign enrollment denied");
                using(var response=await Send(HttpMethod.Put,coursePath+"/enrollments/2",1,enrollment))Check(response.StatusCode==HttpStatusCode.OK,"owner enrolls member");
                var exams=coursePath+"/assessments";
                Guid examId,questionId;byte[] examVersion;
                using(var response=await Send(HttpMethod.Post,exams,2,new{title="Forbidden",passPercent=50}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"assessment learner cannot author");
                using(var response=await Send(HttpMethod.Post,exams,1,new{title="Fixture assessment",passPercent=75}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"assessment create");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    examId=json.RootElement.GetProperty("id").GetGuid();examVersion=json.RootElement.GetProperty("rowVersion").GetBytesFromBase64();
                }
                var exam=exams+$"/{examId:D}";
                using(var response=await Send(HttpMethod.Get,exam,2))Check(response.StatusCode==HttpStatusCode.NotFound,"draft assessment hidden");
                using(var response=await Send(HttpMethod.Post,exam+"/questions",1,new{prompt="Choose",options=new[]{"A","B"},correctIndex=2}))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"invalid answer key denied");
                using(var response=await Send(HttpMethod.Post,exam+"/questions",1,new{prompt="Choose",options=new[]{"A","B"},correctIndex=1}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"assessment question");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));questionId=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Put,exam+"/publish",1,new{rowVersion=examVersion}))
                    Check(response.StatusCode==HttpStatusCode.OK,"assessment publish");
                using(var response=await Send(HttpMethod.Post,exam+"/questions",1,new{prompt="Late",options=new[]{"A","B"},correctIndex=0}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"published assessment immutable");
                using(var response=await Send(HttpMethod.Get,exam,3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign assessment denied");
                using(var response=await Send(HttpMethod.Get,exam,2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"enrolled learner assessment");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("questions")[0].GetProperty("correctIndex").ValueKind==JsonValueKind.Null,"answer key redacted");
                }
                using(var response=await Send(HttpMethod.Post,exam+"/submit",2,new{answers=new[]{new{questionId=Guid.NewGuid(),optionIndex=1}}}))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"foreign question rejected");
                using(var response=await Send(HttpMethod.Post,exam+"/submit",2,new{answers=new[]{new{questionId,optionIndex=1}}}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"assessment submit");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("scorePercent").GetInt32()==100&&json.RootElement.GetProperty("passed").GetBoolean(),"server scoring");
                }
                using(var response=await Send(HttpMethod.Post,exam+"/submit",2,new{answers=new[]{new{questionId,optionIndex=0}}}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"assessment replay denied");
                using(var response=await Send(HttpMethod.Get,exam+"/results",2))Check(response.StatusCode==HttpStatusCode.NotFound,"learner roster denied");
                using(var response=await Send(HttpMethod.Get,exam+"/results",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner assessment results");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("items").GetArrayLength()==1,"assessment results scoped");
                }
                Guid timedId;byte[] timedVersion;
                using(var response=await Send(HttpMethod.Post,exams,1,new{title="Timed assessment",passPercent=50,durationMinutes=5}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"timed assessment create");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    timedId=json.RootElement.GetProperty("id").GetGuid();timedVersion=json.RootElement.GetProperty("rowVersion").GetBytesFromBase64();
                }
                var timed=exams+$"/{timedId:D}";
                Guid timedQuestion;
                using(var response=await Send(HttpMethod.Post,timed+"/questions/copy",1,new{sourceAssessmentId=examId,sourceQuestionId=questionId}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"question snapshot copy");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));timedQuestion=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Put,timed+"/publish",1,new{rowVersion=timedVersion}))
                    Check(response.StatusCode==HttpStatusCode.OK,"timed publish");
                using(var response=await Send(HttpMethod.Get,timed,2))
                {
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(response.StatusCode==HttpStatusCode.OK&&json.RootElement.GetProperty("questions").GetArrayLength()==0,"timed questions hidden before start");
                }
                using(var response=await Send(HttpMethod.Post,timed+"/submit",2,new{answers=new[]{new{questionId=timedQuestion,optionIndex=1}}}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"timed submit before start denied");
                DateTimeOffset timedDeadline;
                using(var response=await Send(HttpMethod.Post,timed+"/start",2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"timed start");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));timedDeadline=json.RootElement.GetProperty("deadlineUtc").GetDateTimeOffset();
                }
                using(var response=await Send(HttpMethod.Post,timed+"/start",2))
                {
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(response.StatusCode==HttpStatusCode.OK&&json.RootElement.GetProperty("deadlineUtc").GetDateTimeOffset()==timedDeadline,"timed retry cannot extend deadline");
                }
                await using(var timingScope=app.Services.CreateAsyncScope())
                {
                    var timingDb=timingScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    var past=DateTimeOffset.UtcNow.AddMinutes(-10);
                    await timingDb.AssessmentStarts.Where(x=>x.TenantId==tenant&&x.CourseId==courseId&&x.AssessmentId==timedId&&x.UserId==2)
                        .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StartedUtc,past).SetProperty(x=>x.DeadlineUtc,past.AddMinutes(5)),ct);
                }
                using(var response=await Send(HttpMethod.Post,timed+"/submit",2,new{answers=new[]{new{questionId=timedQuestion,optionIndex=1}}}))
                    Check(response.StatusCode==HttpStatusCode.Gone,"expired timed attempt denied");
                var sessionsPath=coursePath+"/sessions";
                var sessionInput=new{title="Classroom",culture="en",mode="Hybrid",venue="Room 1",startsUtc=DateTimeOffset.UtcNow.AddHours(1),endsUtc=DateTimeOffset.UtcNow.AddHours(2),capacity=1};
                using(var response=await Send(HttpMethod.Post,sessionsPath,2,sessionInput))Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot schedule classroom");
                Guid classroomId;
                using(var response=await Send(HttpMethod.Post,sessionsPath,1,sessionInput))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner schedules classroom");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));classroomId=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Post,sessionsPath,1,sessionInput))Check(response.StatusCode==HttpStatusCode.Conflict,"overlapping classroom denied");
                var classroomPath=sessionsPath+$"/{classroomId:D}";
                Guid privateChannelId;
                using(var response=await Send(HttpMethod.Post,streaming+$"/centers/{center:D}/channels",1,new{title="Private classroom",description="",mediaKind="Video",timeZoneId="UTC",posterKey="",enabled=true,allowAds=false,dvrSeconds=0,recordingEnabled=false,catchupEnabled=false,maxConcurrentViewers=10,classroomOnly=true,rowVersion=(byte[]?)null}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"private classroom channel created");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));privateChannelId=json.RootElement.GetProperty("id").GetGuid();
                }
                using(var response=await Send(HttpMethod.Put,classroomPath+$"/live/{liveChannelId:D}",1))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"public channel cannot link private classroom");
                using(var response=await Send(HttpMethod.Put,classroomPath+$"/live/{privateChannelId:D}",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot link classroom channel");
                using(var response=await Send(HttpMethod.Put,classroomPath+$"/live/{privateChannelId:D}",1))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"private classroom channel linked");
                using(var response=await Send(HttpMethod.Get,classroomPath+"/live",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"early classroom join denied");
                using(var response=await Send(HttpMethod.Post,streaming+$"/channels/{privateChannelId:D}/audience/sessions",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"direct audience admission denied before class");

                using(var response=await Send(HttpMethod.Put,classroomPath+"/seat",3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign classroom reservation denied");
                using(var response=await Send(HttpMethod.Put,classroomPath+"/seat",2))Check(response.StatusCode==HttpStatusCode.NoContent,"student reserves classroom");
                using(var response=await Send(HttpMethod.Put,classroomPath+"/seat",2))Check(response.StatusCode==HttpStatusCode.NoContent,"classroom reservation retry");
                using(var response=await Send(HttpMethod.Get,classroomPath+"/attendance",1))Check(response.StatusCode==HttpStatusCode.OK,"owner classroom roster");
                using(var response=await Send(HttpMethod.Put,classroomPath+"/attendance/2",1,new{present=true,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"attendance before session denied");
                // Actor 2 is also assigned as an instructor in earlier LMS fixtures.
                // Remove that role for the student-only scenario, then restore it for analytics.
                using(var response=await Send(HttpMethod.Delete,coursePath+"/instructors/2",1))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"remove instructor role for student admission fixture");
                var interactive=classroomPath+"/interactive";
                using(var response=await Send(HttpMethod.Get,interactive+"/policy",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot read owner policy");
                using(var response=await Send(HttpMethod.Get,interactive+"/policy",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner reads unconfigured interactive policy");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(!json.RootElement.GetProperty("configured").GetBoolean() && json.RootElement.GetProperty("rowVersion").ValueKind==JsonValueKind.Null,"policy missing version contract");
                }
                using(var response=await Send(HttpMethod.Put,interactive+"/policy",2,new{enabled=true,studentPublish=false,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot configure interactive room");
                using(var response=await Send(HttpMethod.Put,interactive+"/policy",1,new{enabled=true,studentPublish=false,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"owner configures interactive room");
                using(var response=await Send(HttpMethod.Get,interactive+"/policy",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner reads saved policy");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("configured").GetBoolean() && json.RootElement.GetProperty("enabled").GetBoolean() && json.RootElement.GetProperty("rowVersion").GetBytesFromBase64().Length==8,"policy edit version returned");
                }
                app.Configuration["Learning:Interactive:Enabled"]="true";
                app.Configuration["Learning:Interactive:ApiKey"]="fixture-key";
                app.Configuration["Learning:Interactive:ApiSecret"]="fixture-secret-32-bytes-minimum-123456";
                app.Configuration["Learning:Interactive:Url"]="wss://fixture.invalid";
                using(var response=await Send(HttpMethod.Post,interactive+"/join",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"early interactive grant denied");
                await using(var roomScope=app.Services.CreateAsyncScope())
                {
                    var learningDb=roomScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    var scheduled=await learningDb.ClassroomSessions.SingleAsync(x=>x.TenantId==tenant && x.CourseId==courseId && x.Id==classroomId,ct);
                    scheduled.StartsUtc=DateTimeOffset.UtcNow.AddMinutes(-1);scheduled.EndsUtc=DateTimeOffset.UtcNow.AddMinutes(10);
                    await learningDb.SaveChangesAsync(ct);
                }
                using(var response=await Send(HttpMethod.Post,interactive+"/join",3))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign interactive grant denied");
                using(var response=await Send(HttpMethod.Post,interactive+"/join",2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"reserved student interactive grant");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(!json.RootElement.GetProperty("canPublish").GetBoolean(),"student publishing disabled");
                    var jwt=new JsonWebTokenHandler().ReadJsonWebToken(json.RootElement.GetProperty("token").GetString()!);
                    Check(jwt.Subject=="2" && jwt.Issuer=="fixture-key","interactive token identity");
                }
                using(var response=await Send(HttpMethod.Post,interactive+"/join",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"host interactive grant");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("canShareScreen").GetBoolean(),"host screen permission");
                }
                app.Configuration["Learning:Interactive:WebhookEnabled"]="true";
                const string webhookPath="/api/v1/integrations/livekit/classroom/webhook";
                var eventTime=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var providerEvent=new{id="fixture-join",@event="participant_joined",createdAt=eventTime,room=new{name=$"kian-{tenant:N}-{courseId:N}-{classroomId:N}"},participant=new{identity="2",sid="PA_fixture"}};
                var eventBody=JsonSerializer.SerializeToUtf8Bytes(providerEvent);
                async Task<HttpStatusCode> Webhook(byte[] payload,bool valid)
                {
                    var digest=Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(valid?payload:new byte[]{1}));
                    var token=new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor{
                        Issuer="fixture-key",Expires=DateTime.UtcNow.AddMinutes(1),NotBefore=DateTime.UtcNow.AddSeconds(-5),
                        Claims=new Dictionary<string,object>{{"sha256",digest}},
                        SigningCredentials=new SigningCredentials(new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes("fixture-secret-32-bytes-minimum-123456")),SecurityAlgorithms.HmacSha256)});
                    using var request=new HttpRequestMessage(HttpMethod.Post,webhookPath);
                    request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
                    request.Content=new ByteArrayContent(payload);request.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/webhook+json");
                    using var response=await client.SendAsync(request,ct);
                    return response.StatusCode;
                }
                Check(await Webhook(eventBody,false)==HttpStatusCode.Unauthorized,"webhook body tampering denied");
                Check(await Webhook(eventBody,true)==HttpStatusCode.NoContent,"signed provider join");
                Check(await Webhook(eventBody,true)==HttpStatusCode.NoContent,"webhook replay idempotent");
                using(var response=await Send(HttpMethod.Get,interactive+"/presence/2",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner reads provider presence");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("eventCount").GetInt32()==1 && json.RootElement.GetProperty("pairedPresenceSeconds").GetInt64()==0,"unpaired event not attendance");
                }
                var sampleStart=DateTimeOffset.FromUnixTimeSeconds(eventTime);
                Check(ClassroomPresenceEndpoints.Duration(new[]{
                    new ClassroomPresenceEvent{ParticipantSid="a",Kind="Joined",OccurredUtc=sampleStart},
                    new ClassroomPresenceEvent{ParticipantSid="a",Kind="Left",OccurredUtc=sampleStart.AddSeconds(30)},
                    new ClassroomPresenceEvent{ParticipantSid="b",Kind="Joined",OccurredUtc=sampleStart.AddSeconds(10)},
                    new ClassroomPresenceEvent{ParticipantSid="b",Kind="Left",OccurredUtc=sampleStart.AddSeconds(40)}
                },sampleStart,sampleStart.AddSeconds(35))==35,"presence merges overlap and clips schedule");
                app.Configuration["Learning:Interactive:CaptureEvidenceEnabled"]="true";
                var captureFixtureId=Guid.NewGuid();
                await using(var captureScope=app.Services.CreateAsyncScope())
                {
                    var captureDb=captureScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    captureDb.ClassroomCaptures.Add(new ClassroomCapture{TenantId=tenant,CourseId=courseId,SessionId=classroomId,Id=captureFixtureId,RequestedBy=1,
                        RequestedUtc=DateTimeOffset.UtcNow,UpdatedUtc=DateTimeOffset.UtcNow,State="Accepted",ProviderId="EG_fixture"});
                    await captureDb.SaveChangesAsync(ct);
                }
                byte[] CaptureEvent(string provider,string filename,long bytes)=>JsonSerializer.SerializeToUtf8Bytes(new{@event="egress_ended",
                    egressInfo=new{egressId=provider,roomName=$"kian-{tenant:N}-{courseId:N}-{classroomId:N}",status="EGRESS_COMPLETE",fileResults=new[]{new{filename,size=bytes.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}});
                var canonicalCapture=ClassroomCaptureEndpoints.OutputPath(tenant,courseId,classroomId,captureFixtureId);
                Check(await Webhook(CaptureEvent("EG_fixture","wrong.mp4",100),true)==HttpStatusCode.BadRequest,"capture output path mismatch");
                Check(await Webhook(CaptureEvent("EG_other",canonicalCapture,100),true)==HttpStatusCode.NoContent,"foreign provider id ignored");
                var captureEvent=CaptureEvent("EG_fixture",canonicalCapture,100);
                Check(await Webhook(captureEvent,false)==HttpStatusCode.Unauthorized,"capture webhook tampering denied");
                Check(await Webhook(captureEvent,true)==HttpStatusCode.NoContent,"signed terminal evidence accepted");
                Check(await Webhook(captureEvent,true)==HttpStatusCode.NoContent,"terminal evidence replay idempotent");
                Check(await Webhook(CaptureEvent("EG_fixture",canonicalCapture,200),true)==HttpStatusCode.Conflict,"conflicting terminal evidence denied");
                using(var response=await Send(HttpMethod.Get,interactive+"/capture",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner reads terminal evidence");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("providerCompletionReported").GetBoolean() && !json.RootElement.GetProperty("importReady").GetBoolean(),"provider completion is not import readiness");
                }
                using(var response=await Send(HttpMethod.Post,interactive+"/capture/import/"+Guid.NewGuid().ToString("D"),1))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"capture import disabled by default");
                Check(ClassroomCaptureImport.SourcePath("relative",tenant,courseId,classroomId,captureFixtureId)==null,"relative capture root rejected");
                var importTemp=Path.Combine(Path.GetTempPath(),"kian-capture-"+Guid.NewGuid().ToString("N"));
                try
                {
                    var importPath=ClassroomCaptureImport.SourcePath(importTemp,tenant,courseId,classroomId,captureFixtureId)!;
                    Directory.CreateDirectory(Path.GetDirectoryName(importPath)!);
                    byte[] sampleMp4=[0,0,0,12,102,116,121,112,0,0,0,0];
                    await File.WriteAllBytesAsync(importPath,sampleMp4,ct);
                    Check(await ClassroomCaptureImport.ReadSource(importPath,12,ct) is {Length:12},"canonical capture source read");
                    await using(var captureStream=await ClassroomCaptureImport.OpenSource(importPath,12,ct))
                    {
                        Check(captureStream is not null && captureStream.Position==0,"streaming capture source rewound");
                    }
                    Check(await ClassroomCaptureImport.OpenSource(importPath,ClassroomCaptureImport.StreamingLimit+1,ct)==null,"streaming capture limit");
                    Check(MultipartMediaStore.ExpectedPart(16L*1024*1024+1,1)==16L*1024*1024 &&
                        MultipartMediaStore.ExpectedPart(16L*1024*1024+1,2)==1,"server multipart exact final part");
                    Check(MultipartMediaStore.ExpectedPart(2L*1024*1024*1024,128)==16L*1024*1024,"server multipart maximum boundary");
                    await using(var largeCapture=new FileStream(importPath,FileMode.Open,FileAccess.Write,FileShare.None))
                        largeCapture.SetLength(ClassroomCaptureImport.Limit+1L);
                    await using(var largeRead=await ClassroomCaptureImport.OpenSource(importPath,ClassroomCaptureImport.Limit+1L,ct))
                        Check(largeRead is not null && largeRead.Length==ClassroomCaptureImport.Limit+1L,"large capture opened without full allocation");
                    await File.WriteAllBytesAsync(importPath,sampleMp4,ct);
                    Check(await ClassroomCaptureImport.ReadSource(importPath,13,ct)==null,"capture source size mismatch");
                    Check(await ClassroomCaptureImport.ReadSource(importPath,ClassroomCaptureImport.Limit+1L,ct)==null,"capture source bounded");
                    sampleMp4[4]=0;await File.WriteAllBytesAsync(importPath,sampleMp4,ct);
                    Check(await ClassroomCaptureImport.ReadSource(importPath,12,ct)==null,"capture source signature rejected");
                }
                finally{if(Directory.Exists(importTemp))Directory.Delete(importTemp,true);}
                await using(var recoveryScope=app.Services.CreateAsyncScope())
                {
                    var recoveryDb=recoveryScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    var recoveryNow=DateTimeOffset.UtcNow;
                    Check(!await ClassroomCaptureRecoveryWorker.Due(recoveryDb,recoveryNow).AnyAsync(x=>x.Id==captureFixtureId,ct),"terminal capture excluded from stop recovery");
                    var captureQuery=recoveryDb.ClassroomCaptures.Where(x=>x.Id==captureFixtureId);
                    await captureQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.TerminalEvidenceUtc,(DateTimeOffset?)null)
                        .SetProperty(x=>x.TerminalStatus,(int?)null).SetProperty(x=>x.ReportedBytes,(long?)null)
                        .SetProperty(x=>x.State,"Stopping").SetProperty(x=>x.RequestedUtc,recoveryNow.AddMinutes(-4))
                        .SetProperty(x=>x.UpdatedUtc,recoveryNow.AddMinutes(-3)),ct);
                    var sessionQuery=recoveryDb.ClassroomInteractivePolicies.Where(x=>x.TenantId==tenant && x.CourseId==courseId && x.SessionId==classroomId);
                    await sessionQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Enabled,false),ct);
                    var calls=0;
                    Check(await ClassroomCaptureRecoveryWorker.Sweep(recoveryDb,recoveryNow,(row,token)=>{calls++;return Task.FromResult(false);},ct)==1 && calls==1,"stale stop recovered");
                    Check(await captureQuery.AnyAsync(x=>x.State=="StopUncertain" && x.AutomaticStopAttempts==1 && x.NextStopCheckUtc!=null,ct),"retry state persisted");
                    Check(await ClassroomCaptureRecoveryWorker.Sweep(recoveryDb,recoveryNow,(row,token)=>Task.FromResult(true),ct)==0,"stop retry not due");
                    await captureQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NextStopCheckUtc,(DateTimeOffset?)recoveryNow.AddSeconds(-1)),ct);
                    Check(await ClassroomCaptureRecoveryWorker.Sweep(recoveryDb,recoveryNow,(row,token)=>Task.FromResult(true),ct)==1,"retry accepted");
                    Check(await captureQuery.AnyAsync(x=>x.State=="StopAccepted" && x.AutomaticStopAttempts==2,ct),"accepted stop persisted");
                    await sessionQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Enabled,true),ct);
                    await captureQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.TerminalEvidenceUtc,(DateTimeOffset?)recoveryNow)
                        .SetProperty(x=>x.TerminalStatus,(int?)3).SetProperty(x=>x.ReportedBytes,(long?)100),ct);
                }
                await using(var unknownScope=app.Services.CreateAsyncScope())
                {
                    var unknownDb=unknownScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    var unknownQuery=unknownDb.ClassroomCaptures.Where(x=>x.Id==captureFixtureId);
                    var stale=DateTimeOffset.UtcNow.AddMinutes(-3);
                    await unknownQuery.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ProviderId,(string?)null)
                        .SetProperty(x=>x.State,"Uncertain").SetProperty(x=>x.RequestedUtc,stale.AddMinutes(-1))
                        .SetProperty(x=>x.UpdatedUtc,stale).SetProperty(x=>x.TerminalEvidenceUtc,(DateTimeOffset?)null)
                        .SetProperty(x=>x.TerminalStatus,(int?)null).SetProperty(x=>x.ReportedBytes,(long?)null),ct);
                    Check(await Webhook(captureEvent,true)==HttpStatusCode.Conflict,"unknown capture recovery disabled by default");
                    app.Configuration["Learning:Interactive:CaptureUnknownRecoveryEnabled"]="true";
                    Check(await Webhook(CaptureEvent("EG_other","wrong.mp4",100),true)==HttpStatusCode.BadRequest,"unknown capture wrong attempt path denied");
                    Check(await Webhook(captureEvent,false)==HttpStatusCode.Unauthorized,"unknown capture unsigned evidence denied");
                    Check(await Webhook(captureEvent,true)==HttpStatusCode.NoContent,"stale unknown capture recovered from exact signed evidence");
                    Check(await unknownQuery.AnyAsync(x=>x.ProviderId=="EG_fixture" && x.State=="Accepted" && x.TerminalStatus==3 && x.ReportedBytes==100,ct),"recovered identity and evidence persisted");
                    Check(await Webhook(captureEvent,true)==HttpStatusCode.NoContent,"recovered evidence replay idempotent");
                    using(var response=await Send(HttpMethod.Get,classroomPath+"/interactive/recordings/lifecycle",1))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK,"owner recording lifecycle report");
                        var report=await response.Content.ReadAsStringAsync(ct);
                        Check(!report.Contains("EG_fixture") && !report.Contains("uploadId"),"lifecycle report hides provider identifiers");
                    }
                    using(var response=await Send(HttpMethod.Get,classroomPath+"/interactive/recordings/lifecycle",3))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"foreign lifecycle report denied");
                    app.Configuration["Learning:Interactive:CaptureUnknownRecoveryEnabled"]="false";
                }
                app.Configuration["Learning:Interactive:CaptureEvidenceEnabled"]="false";
                app.Configuration["Learning:Interactive:WebhookEnabled"]="false";
                using(var response=await Send(HttpMethod.Put,interactive+"/hand",2,new{raised=true}))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"student requests speaking");
                using(var response=await Send(HttpMethod.Get,interactive+"/participants",1))
                    Check(response.StatusCode==HttpStatusCode.OK,"reviewer reads grant evidence");
                using(var response=await Send(HttpMethod.Put,coursePath+"/instructors/2",1,new{role="Instructor",displayName="Fixture instructor"}))
                    Check(response.StatusCode==HttpStatusCode.OK,"restore scoped instructor role");
                using(var response=await Send(HttpMethod.Post,interactive+"/join",2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"assigned instructor interactive grant");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("role").GetString()=="Host" && json.RootElement.GetProperty("canPublish").GetBoolean(),"assigned instructor host permissions");
                }
                using(var response=await Send(HttpMethod.Get,classroomPath+"/live",2))
                    Check(response.StatusCode==HttpStatusCode.OK,"active private classroom join");
                using(var response=await Send(HttpMethod.Put,classroomPath+"/attendance/2",1,new{present=true,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"manual attendance recorded");
                using(var response=await Send(HttpMethod.Get,classroomPath+"/attendance",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"roster after attendance");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.EnumerateArray().Any(row=>row.GetProperty("userId").GetInt64()==2 && row.GetProperty("rowVersion").GetBytesFromBase64().Length==8),"attendance edit version returned");
                }
                using(var response=await Send(HttpMethod.Post,interactive+"/runtime/close",1))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"runtime disabled by default");
                app.Configuration["Learning:Interactive:RuntimeEnabled"]="true";
                using(var response=await Send(HttpMethod.Post,interactive+"/runtime/close",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"instructor cannot close provider room");
                using(var response=await Send(HttpMethod.Post,interactive+"/runtime/close",1))
                    Check(response.StatusCode==HttpStatusCode.ServiceUnavailable,"runtime requires valid provider configuration");
                app.Configuration["Learning:Interactive:RuntimeEnabled"]="false";
                using(var response=await Send(HttpMethod.Post,interactive+"/capture/start",1,new{noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"capture disabled by default");
                app.Configuration["Learning:Interactive:CaptureEnabled"]="true";
                using(var response=await Send(HttpMethod.Post,interactive+"/capture/start",2,new{noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"instructor cannot start capture");
                using(var response=await Send(HttpMethod.Post,interactive+"/capture/start",1,new{noticeAndRightsConfirmed=false}))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"capture notice required");
                using(var response=await Send(HttpMethod.Post,interactive+"/capture/start",1,new{noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.ServiceUnavailable,"capture requires provider settings");
                Check(ClassroomCaptureEndpoints.OutputPath(tenant,courseId,classroomId,Guid.Empty)==$"classroom/{tenant:N}/{courseId:N}/{classroomId:N}/{Guid.Empty:N}.mp4","canonical capture output path");
                app.Configuration["Learning:Interactive:CaptureEnabled"]="false";
                using(var response=await Send(HttpMethod.Post,interactive+"/runtime/participants/2/revoke",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"self revoke denied");
                using(var response=await Send(HttpMethod.Post,interactive+"/runtime/participants/2/revoke",1))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"owner revokes interactive admission");
                using(var response=await Send(HttpMethod.Post,interactive+"/join",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"revoked instructor cannot rejoin");
                var classroomRecordingPath=interactive+"/recordings";
                using(var response=await Send(HttpMethod.Post,classroomRecordingPath,1,new{contentId=content,retentionDays=30,noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"recording import disabled by default");
                app.Configuration["Learning:Interactive:RecordingImportEnabled"]="true";
                using(var response=await Send(HttpMethod.Post,classroomRecordingPath,2,new{contentId=content,retentionDays=30,noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"instructor cannot import recording");
                using(var response=await Send(HttpMethod.Post,classroomRecordingPath,1,new{contentId=content,retentionDays=30,noticeAndRightsConfirmed=false}))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"recording rights acknowledgement required");
                using(var response=await Send(HttpMethod.Post,classroomRecordingPath,1,new{contentId=content,retentionDays=30,noticeAndRightsConfirmed=true}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"published content cannot be recording import target");
                using(var response=await Send(HttpMethod.Get,classroomRecordingPath,1))
                    Check(response.StatusCode==HttpStatusCode.OK,"owner recording catalog");
                // Database guard also protects against accidental state changes outside the API.
                await using(var privacyScope=app.Services.CreateAsyncScope())
                {
                    var libraryDb=privacyScope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                    var privateDraft=new LibraryContent{TenantId=tenant,Title="Private classroom fixture",Description="",Kind="Program",Structure="Single",MediaKind="Video",Language="en",ClassroomPrivate=true,CreatedUtc=DateTimeOffset.UtcNow};
                    libraryDb.Contents.Add(privateDraft);await libraryDb.SaveChangesAsync(ct);
                    Check(!await PlaybackAccess.EntitledAsync(libraryDb,tenant,privateDraft.Id,2,DateTimeOffset.UtcNow,ct),"private classroom excluded from generic playback entitlement");
                    var blocked=false;
                    try{await libraryDb.Contents.Where(x=>x.TenantId==tenant && x.Id==privateDraft.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Published"),ct);}
                    catch(Microsoft.Data.SqlClient.SqlException ex) when(ex.Number==547){blocked=true;}
                    Check(blocked,"database rejects private classroom publication");
                    var learningDb=privacyScope.ServiceProvider.GetRequiredService<LearningDbContext>();
                    var lifecycleNow=DateTimeOffset.UtcNow;
                    var expiredRecording=new ClassroomRecording{TenantId=tenant,CourseId=courseId,SessionId=classroomId,ContentId=privateDraft.Id,
                        RequestedBy=1,RequestedUtc=lifecycleNow.AddDays(-2),RetainUntilUtc=lifecycleNow.AddDays(-1)};
                    learningDb.ClassroomRecordings.Add(expiredRecording);await learningDb.SaveChangesAsync(ct);
                    await ClassroomRecordingLifecycle.Sweep(learningDb,libraryDb,lifecycleNow,ct);
                    var lifecycleRow=await learningDb.ClassroomRecordings.AsNoTracking().SingleAsync(x=>x.TenantId==tenant && x.Id==expiredRecording.Id,ct);
                    Check(lifecycleRow.WithdrawnUtc!=null && lifecycleRow.ArchivedUtc!=null && lifecycleRow.WithdrawalReason=="Retention expired","expired recording withdrawn and archived");
                    Check(await libraryDb.Contents.AnyAsync(x=>x.Id==privateDraft.Id && x.Status=="Archived",ct),"private library target archived");
                    await ClassroomRecordingLifecycle.Sweep(learningDb,libraryDb,lifecycleNow.AddMinutes(1),ct);
                    Check(await learningDb.ClassroomRecordings.AnyAsync(x=>x.Id==expiredRecording.Id && x.WithdrawnUtc==lifecycleRow.WithdrawnUtc,ct),"retention retry preserves audit");
                    using(var response=await Send(HttpMethod.Get,classroomRecordingPath+"/cleanup-candidates",1))
                        Check(response.StatusCode==HttpStatusCode.OK,"owner sees cleanup candidates");
                    using(var response=await Send(HttpMethod.Get,classroomRecordingPath+"/cleanup-candidates",2))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"nonowner cleanup candidates denied");
                }
                app.Configuration["Learning:Interactive:RecordingImportEnabled"]="false";
                using(var response=await Send(HttpMethod.Get,interactive+"/archive",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"archive disabled by default");
                var archiveClock=DateTimeOffset.UtcNow;
                Check(ClassroomArchiveEndpoints.ArchiveLifetime(archiveClock.AddHours(1),archiveClock)==15,"archive signed URL capped");
                Check(ClassroomArchiveEndpoints.ArchiveLifetime(archiveClock.AddSeconds(3),archiveClock)==2,"archive signed URL clipped");
                Check(ClassroomArchiveEndpoints.ArchiveLifetime(archiveClock.AddSeconds(1),archiveClock)==0,"archive near expiry denied");
                Check(ClassroomArchiveEndpoints.ArchiveLifetime(archiveClock.AddDays(-1),archiveClock)==0,"archive expired denied");
                app.Configuration["Learning:Interactive:ArchiveEnabled"]="true";
                using(var response=await Send(HttpMethod.Get,interactive+"/archive",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"active or revoked class cannot expose archive");
                using(var response=await Send(HttpMethod.Get,interactive+"/archive",3))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign archive denied");
                using(var response=await Send(HttpMethod.Get,interactive+"/archive/"+Guid.NewGuid().ToString("D")+"/media",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"original archive delivery disabled by default");
                app.Configuration["Learning:Interactive:ArchiveEnabled"]="false";
                // Seat release after start must be denied; preserve participation evidence.
                using(var response=await Send(HttpMethod.Delete,classroomPath+"/seat",2))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"seat release after start denied");
                using(var response=await Send(HttpMethod.Put,progressPath,2,new{percent=70}))Check(response.StatusCode==HttpStatusCode.OK,"student progress saved");
                using(var response=await Send(HttpMethod.Put,progressPath,2,new{percent=10}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"progress retry");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));Check(json.RootElement.GetProperty("percent").GetInt32()==70,"monotonic progress");
                }
                using(var response=await Send(HttpMethod.Get,coursePath+"/progress",3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign progress denied");
                using(var response=await Send(HttpMethod.Get,coursePath+"/analytics",2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"assigned instructor analytics");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("selfReportedAverage").GetDecimal()==70m,"learning average includes missing progress");
                }
                using(var response=await Send(HttpMethod.Get,coursePath+"/analytics",3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign analytics denied");
                using(var response=await Send(HttpMethod.Put,coursePath+"/offers/USD",1,new{amount=0m,accessDays=7,enabled=true,rowVersion=(byte[]?)null}))
                    Check(response.StatusCode==HttpStatusCode.OK,"free course offer configured");
                var freeOrderPath=coursePath+$"/orders/{Guid.NewGuid():D}";
                using(var response=await Send(HttpMethod.Put,freeOrderPath,2,new{currency="USD",expectedAmount=0m,expectedAccessDays=7}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"free course fulfillment");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));Check(json.RootElement.GetProperty("status").GetString()=="Fulfilled","free order fulfilled");
                }
                using(var response=await Send(HttpMethod.Put,freeOrderPath,2,new{currency="USD",expectedAmount=0m,expectedAccessDays=7}))
                    Check(response.StatusCode==HttpStatusCode.OK,"free order retry");
                using(var response=await Send(HttpMethod.Put,coursePath+$"/orders/{Guid.NewGuid():D}",2,new{currency="USD",expectedAmount=0m,expectedAccessDays=7}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"repeated free grant denied");
                using(var response=await Send(HttpMethod.Get,learning+$"/centers/{center:D}/commerce-report",1))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"owner commerce report");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));Check(json.RootElement.GetProperty("items").GetArrayLength()==1,"currency reporting of fulfilled free order");
                }
                using(var response=await Send(HttpMethod.Get,learning+$"/centers/{center:D}/commerce-report",2))Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot view commerce report");
                using(var response=await Send(HttpMethod.Put,learning+$"/orders/{orderId:D}/confirm",2,new{amount=25m,currency="EUR",reference="fixture"}))
                    Check(response.StatusCode==HttpStatusCode.Forbidden,"student cannot confirm payment");
                using(var response=await Send(HttpMethod.Post,coursePath+"/certificates/2",1,new{culture="fa"}))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"certificate requires reviewed completion");
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2",1))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"incomplete course cannot be reviewed complete");
                using(var response=await Send(HttpMethod.Put,progressPath,2,new{percent=100}))Check(response.StatusCode==HttpStatusCode.OK,"student completes progress");
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2",2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"self review denied");
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2",1))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"owner reviews completion");
                Guid certId;
                using(var response=await Send(HttpMethod.Post,coursePath+"/certificates/2",1,new{culture="fa"}))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"certificate issued");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));certId=json.RootElement.GetProperty("id").GetGuid();
                    Check(json.RootElement.GetProperty("courseTitle").GetString()=="دوره","certificate translation snapshot");
                }
                var certPath=learning+$"/certificates/{certId:D}";
                using(var response=await Send(HttpMethod.Get,certPath,2))Check(response.StatusCode==HttpStatusCode.OK,"certificate holder reads");
                using(var response=await Send(HttpMethod.Get,certPath,3))Check(response.StatusCode==HttpStatusCode.NotFound,"foreign certificate denied");
                using(var response=await Send(HttpMethod.Post,certPath+"/revoke",2,new{reason="fixture"}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"holder cannot revoke certificate");
                using(var response=await Send(HttpMethod.Post,certPath+"/revoke",1,new{reason="fixture"}))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"owner revokes certificate");
                using(var response=await Send(HttpMethod.Get,certPath,2))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"revoked certificate remains visible");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));Check(!json.RootElement.GetProperty("valid").GetBoolean(),"revoked certificate invalid");
                }
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2/revoke",2,new{reason="fixture"}))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"student cannot revoke completion");
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2/revoke",1,new{reason="fixture"}))
                    Check(response.StatusCode==HttpStatusCode.NoContent,"owner revokes completion");
                using(var response=await Send(HttpMethod.Post,coursePath+"/completions/2",1))
                    Check(response.StatusCode==HttpStatusCode.Conflict,"revoked review cannot silently reissue");
                app.Configuration["Learning:Commerce:ManualConfirmationEnabled"]="true";
                var paidOrder=Guid.NewGuid();
                using(var response=await Send(HttpMethod.Put,coursePath+$"/orders/{paidOrder:D}",2,new{currency="EUR",expectedAmount=25m,expectedAccessDays=30}))
                    Check(response.StatusCode==HttpStatusCode.OK,"paid order for confirmation");
                var confirmPath=learning+$"/orders/{paidOrder:D}/confirm";
                var payment=new{amount=25m,currency="EUR",reference="fixture-"+paidOrder.ToString("N")};
                using(var response=await Send(HttpMethod.Put,confirmPath,2,payment,platformAdmin:true))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"admin cannot confirm own payment");
                using(var response=await Send(HttpMethod.Put,confirmPath,1,payment,platformAdmin:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK,"admin confirmed reconciled payment");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));Check(json.RootElement.GetProperty("status").GetString()=="Fulfilled","paid order fulfilled");
                }
                using(var response=await Send(HttpMethod.Put,confirmPath,1,payment,platformAdmin:true))
                    Check(response.StatusCode==HttpStatusCode.OK,"paid confirmation retry");
                using(var response=await Send(HttpMethod.Delete,coursePath+"/enrollments/2",1))Check(response.StatusCode==HttpStatusCode.NoContent,"revoke enrollment");
                using(var response=await Send(HttpMethod.Put,progressPath,2,new{percent=100}))Check(response.StatusCode==HttpStatusCode.NotFound,"revoked progress denied");
                var audiencePath=streaming+$"/channels/{liveChannelId:D}/audience";
                var adStart=DateTimeOffset.UtcNow.AddMinutes(-5);
                Check(LiveAdvertisingEndpoints.BreakKey(adStart,adStart.AddSeconds(120),60)=="live-period-2","server calculated live interval");
                var adAsset=Guid.NewGuid();
                Check(LiveAdDelivery.ParseAsset($"tenants/{tenant:D}/assets/{adAsset:D}/original",tenant)==adAsset,"canonical ad asset");
                Check(LiveAdDelivery.ParseAsset($"tenants/{other:D}/assets/{adAsset:D}/original",tenant) is null,"foreign ad asset denied");
                Check(!LiveAdDelivery.ValidEvent("Complete",30,30,1,true,false),"premature completion denied");
                Check(LiveAdDelivery.ValidEvent("Complete",30,30,30,true,false),"plausible completion telemetry");
                Check(!LiveAdDelivery.ValidEvent("Click",5,30,5,false,false),"event without start denied");
                Check(!LiveAdDelivery.ValidEvent("Skip",5,30,5,true,true),"terminal event denied");
                Check(LiveAdAnalytics.EstimateCpm(250,20m,"CPM")==5m,"nonbillable CPM estimate");
                Check(LiveAdAnalytics.EstimateCpm(250,20m,"CPC") is null,"unsupported revenue model not estimated");
                await using(var advertisingScope=app.Services.CreateAsyncScope())
                {
                    var ads=advertisingScope.ServiceProvider.GetRequiredService<AdvertisingDbContext>();
                    var nowAd=DateTimeOffset.UtcNow;
                    var advertiser=new Advertiser{OwnerTenantId=tenant,Name="Fixture advertiser",Active=true};
                    var campaign=new AdCampaign{OwnerTenantId=tenant,AdvertiserId=advertiser.Id,Name="Fixture campaign",Active=true,Approved=true,
                        StartUtc=nowAd.AddDays(-1),EndUtc=nowAd.AddDays(1),Priority=1,Weight=1,Currency="EUR",PricingModel="CPM",UnitPrice=20m};
                    var creative=new AdCreative{CampaignId=campaign.Id,Name="Fixture audio",MediaKind="Audio",DurationSeconds=10,
                        Active=true,Approved=true,MediaKey=$"tenants/{tenant:D}/assets/{adAsset:D}/original"};
                    ads.AdvertiserRows.Add(advertiser);ads.AdCampaignRows.Add(campaign);ads.AdCreativeRows.Add(creative);
                    ads.AdvertisingPolicyRows.Add(new AdvertisingPolicy{TenantId=tenant,CenterId=center,Mode="TenantExclusive",Enabled=true,
                        MidRollSeconds=60,MaxAdSeconds=30,MaxAdsPerBreak=1});
                    ads.AdTargetRows.Add(new AdTarget{CampaignId=campaign.Id,TenantId=tenant,CenterId=center,Placement="Live"});
                    await ads.SaveChangesAsync(ct);
                    var decisions=advertisingScope.ServiceProvider.GetRequiredService<AdDecisionService>();
                    var adRequest=new AdRequest(Guid.NewGuid(),"fixture-live","Live",null,"Audio",0,15);
                    var choice=await decisions.SelectAsync(tenant,center,2,adRequest,ct);
                    Check(choice is not null && choice.CreativeId==creative.Id,"eligible live campaign selected in SQL");
                    var replay=await decisions.SelectAsync(tenant,center,2,adRequest,ct);
                    Check(replay?.DeliveryId==choice!.DeliveryId,"live decision idempotent");
                    Check(await decisions.SelectAsync(tenant,center,2,adRequest with{SessionId=Guid.NewGuid()},ct) is null,"cross-session live cooldown");
                    Check(await decisions.SelectAsync(other,center,2,adRequest,ct) is null,"foreign advertising decision denied");
                    using(var response=await Send(HttpMethod.Post,adRoot+$"/creatives/{creative.Id:D}/deactivate",3))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"foreign creative deactivation denied");
                    using(var response=await Send(HttpMethod.Post,adRoot+$"/creatives/{creative.Id:D}/deactivate",1))
                        Check(response.StatusCode==HttpStatusCode.NoContent,"owner deactivates creative");
                    Check(await decisions.SelectAsync(tenant,center,2,adRequest,ct) is null,"deactivated creative replay denied");
                }
                using(var adResponse=await Send(HttpMethod.Get,streaming+$"/centers/{center:D}/advertising/live-report",1))
                {
                    Check(adResponse.StatusCode==HttpStatusCode.OK,"owner live ad report");
                    using var report=JsonDocument.Parse(await adResponse.Content.ReadAsStringAsync(ct));
                    Check(!report.RootElement.GetProperty("billable").GetBoolean() && report.RootElement.GetProperty("items").GetArrayLength()==1,"nonbillable report from SQL");
                }
                using(var adResponse=await Send(HttpMethod.Get,streaming+$"/centers/{center:D}/advertising/live-report",3))
                    Check(adResponse.StatusCode==HttpStatusCode.NotFound,"foreign live ad report denied");

                Check(LiveAdvertisingEndpoints.BreakKey(adStart,adStart.AddSeconds(135),60) is null,"outside live cue window");
                Check(LiveAdvertisingEndpoints.BreakKey(adStart,adStart.AddSeconds(10),60) is null,"no premature live ad");
                Check(LiveAdvertisingEndpoints.BreakKey(adStart,adStart.AddSeconds(120),10) is null,"invalid live frequency");
                using(var adResponse=await Send(HttpMethod.Post,audiencePath+$"/sessions/{Guid.NewGuid():D}/advertising/decision",2,new {cueId=(Guid?)null}))
                    Check(adResponse.StatusCode==HttpStatusCode.NotFound,"live ads disabled by default");
                using(var adResponse=await Send(HttpMethod.Get,streaming+$"/channels/{liveChannelId:D}/advertising/breaks",3))
                    Check(adResponse.StatusCode==HttpStatusCode.NotFound,"foreign live break catalog denied");

                using(var audienceResponse=await Send(HttpMethod.Post,audiencePath+"/sessions",3))
                    Check(audienceResponse.StatusCode==HttpStatusCode.NotFound,"foreign audience admission denied");
                Guid audienceId;
                using(var audienceResponse=await Send(HttpMethod.Post,audiencePath+"/sessions",2))
                {
                    Check(audienceResponse.StatusCode==HttpStatusCode.OK,"member audience reservation");
                    using var audienceJson=JsonDocument.Parse(await audienceResponse.Content.ReadAsStringAsync(ct));
                    audienceId=audienceJson.RootElement.GetProperty("id").GetGuid();
                    Check(!audienceJson.RootElement.GetProperty("deliveryAvailable").GetBoolean(),"reservation not media authorization");
                }
                using(var audienceResponse=await Send(HttpMethod.Put,audiencePath+$"/sessions/{audienceId:D}/heartbeat",1))
                    Check(audienceResponse.StatusCode==HttpStatusCode.NotFound,"other user heartbeat denied");
                using(var audienceResponse=await Send(HttpMethod.Put,audiencePath+$"/sessions/{audienceId:D}/heartbeat",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.OK,"own audience heartbeat");
                // Exercise delivery through the actual API and SQL authorization, using synthetic snapshot bytes.
                var deliveryRoot=Path.Combine(Path.GetTempPath(),"kian-delivery-fixture-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(deliveryRoot);
                try
                {
                    await db.LivePublisherLeases.Where(x=>x.Id==pilotLease.Value).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                    var deliveryWorker=Guid.NewGuid();
                    var deliveryLease=await encoderAdmission.ClaimAsync(tenant,liveChannelId,pilotLease.Value,deliveryWorker,2,4,3,ct);
                    Check(deliveryLease.HasValue,"snapshot delivery fixture claim");
                    var generation=deliveryLease.Value;
                    var target=LiveRenditionSnapshot.Provision(deliveryRoot,tenant,liveChannelId,pilotLease.Value,generation)!;
                    using(var output=LiveRenditionOutput.Create(generation))
                    {
                        File.WriteAllText(Path.Combine(output.DirectoryPath,"master.m3u8"),"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=80000\na0_index.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=160000\na1_index.m3u8\n");
                        for(var i=0;i<2;i++)
                        {
                            var manifest="#EXTM3U\n#EXT-X-TARGETDURATION:1\n";
                            for(var n=0;n<3;n++)
                            {
                                var name=$"a{i}_seg{n:D6}.ts";
                                File.WriteAllBytes(Path.Combine(output.DirectoryPath,name),[1,2,3]);
                                manifest+="#EXTINF:1,\n"+name+"\n";
                            }
                            File.WriteAllText(Path.Combine(output.DirectoryPath,$"a{i}_index.m3u8"),manifest+"#EXT-X-ENDLIST\n");
                        }
                        Check(await LiveRenditionSnapshot.PublishAsync(output,deliveryRoot,tenant,liveChannelId,pilotLease.Value,generation,false,ct),"delivery fixture published");
                    }
                    Check(await encoderAdmission.ReleaseAsync(tenant,generation,deliveryWorker,ct,"Completed"),"delivery fixture completed");
                    var recordingPath=streaming+$"/channels/{liveChannelId:D}/recordings";
                    using(var response=await Send(HttpMethod.Get,recordingPath,1))
                        Check(response.StatusCode==HttpStatusCode.OK,"owner recording catalog");
                    using(var response=await Send(HttpMethod.Get,recordingPath,3))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"foreign recording catalog denied");
                    Check(!await LiveRecordingArchive.RegisterAsync(db,deliveryRoot,other,liveChannelId,pilotLease.Value,generation,67108864,ct),"foreign archive registration denied");
                    Check(!await LiveRecordingArchive.RegisterAsync(db,deliveryRoot,tenant,liveChannelId,pilotLease.Value,generation,1,ct),"invalid archive budget denied");
                    using(var response=await Send(HttpMethod.Get,recordingPath+$"/{Guid.NewGuid():D}/preview/master.m3u8",1))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"recording preview disabled");
                    using(var response=await Send(HttpMethod.Post,recordingPath+$"/{Guid.NewGuid():D}/convert",1))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"recording conversion disabled");
                    app.Configuration["LiveStreaming:Recording:ConversionEnabled"]="true";
                    using(var response=await Send(HttpMethod.Post,recordingPath+$"/{Guid.NewGuid():D}/convert",3))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"foreign conversion denied even without storage services");
                    app.Configuration["LiveStreaming:Recording:ConversionEnabled"]="false";
                    Check(LiveRecordingConversion.Arguments(false).Contains("a1_index.m3u8") && LiveRecordingConversion.Arguments(true).Contains("v1_index.m3u8"),"fixed archive conversion inputs");

                    var discovery=audiencePath+$"/sessions/{audienceId:D}/renditions";
                    var master=discovery+$"/{generation:D}/master.m3u8";
                    var segment=discovery+$"/{generation:D}/a0_seg000000.ts";
                    app.Configuration["LiveStreaming:Transcoding:SnapshotRoot"]=deliveryRoot;
                    using(var response=await Send(HttpMethod.Get,master,2))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"snapshot delivery disabled by default");
                    app.Configuration["LiveStreaming:Transcoding:SnapshotDeliveryEnabled"]="true";
                    using(var response=await Send(HttpMethod.Get,discovery,2))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK,"authorized snapshot discovery");
                        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                        Check(json.RootElement.GetProperty("generation").GetGuid()==generation,"discovered correct generation");
                    }
                    using(var response=await Send(HttpMethod.Get,master,2))
                        Check(response.StatusCode==HttpStatusCode.OK,"authorized master delivery");
                    using(var response=await Send(HttpMethod.Get,segment,2))
                        Check(response.StatusCode==HttpStatusCode.OK && (await response.Content.ReadAsByteArrayAsync(ct)).Length==3,"authorized segment delivery");
                    using(var response=await Send(HttpMethod.Get,master,1))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"other user snapshot denied");
                    using(var response=await Send(HttpMethod.Get,discovery,3))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"foreign snapshot discovery denied");
                    await db.LiveTranscodingLeases.Where(x=>x.Id==generation).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(-3)),ct);
                    using(var response=await Send(HttpMethod.Get,master,2))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"expired generation denied");
                    await LiveRenditionCleanup.SweepAsync(db,deliveryRoot,DateTimeOffset.UtcNow,ct);
                    Check(!Directory.Exists(target),"expired snapshot removed");
                    Check(await db.LiveTranscodingLeases.AsNoTracking().AnyAsync(x=>x.Id==generation && x.SnapshotCleanedUtc!=null,ct),"cleanup progress persisted");
                }
                finally
                {
                    app.Configuration["LiveStreaming:Transcoding:SnapshotDeliveryEnabled"]="false";
                    if(Directory.Exists(deliveryRoot))Directory.Delete(deliveryRoot,true);
                }
                await db.LivePublisherLeases.Where(x=>x.Id==pilotLease.Value).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                var hlsPath=audiencePath+$"/sessions/{audienceId:D}/hls/index.m3u8";
                using(var mediaResponse=await Send(HttpMethod.Get,hlsPath,2))
                    Check(mediaResponse.StatusCode==HttpStatusCode.NotFound,"live delivery disabled by default");
                app.Configuration["LiveStreaming:Hls:Enabled"]="true";
                using(var mediaResponse=await Send(HttpMethod.Get,hlsPath,1))
                    Check(mediaResponse.StatusCode==HttpStatusCode.NotFound,"foreign session media denied");
                using(var mediaResponse=await Send(HttpMethod.Get,hlsPath,2))
                    Check(mediaResponse.StatusCode==HttpStatusCode.ServiceUnavailable,"missing private origin fails closed");
                using(var mediaResponse=await Send(HttpMethod.Get,hlsPath+"?external=1",2))
                    Check(mediaResponse.StatusCode==HttpStatusCode.BadRequest,"unexpected HLS query denied");
                await CheckLiveDeliveryAsync(app,db,liveOrigin,tenant,liveChannelId,sourceId,pilotLease.Value,hlsPath,
                    (method,path,actor)=>Send(method,path,actor),ct);
                app.Configuration["LiveStreaming:Hls:Enabled"]="false";
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:2,\nseg1.mp4\n") is not null,"relative manifest accepted");
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\nhttps://evil.invalid/seg.ts\n") is null,"external manifest URI rejected");
                var lowLatencyManifest="#EXTM3U\n#EXT-X-PART-INF:PART-TARGET=0.2\n#EXT-X-PART:DURATION=0.2,URI=\"part1.mp4\"\n#EXT-X-PRELOAD-HINT:TYPE=PART,URI=\"part2.mp4\"\n";
                Check(LiveHlsEndpoints.Rewrite(lowLatencyManifest) is null,"LL-HLS disabled by default");
                Check(LiveHlsEndpoints.Rewrite(lowLatencyManifest,true) is not null,"relative LL-HLS parts accepted by pilot parser");
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-SERVER-CONTROL:CAN-BLOCK-RELOAD=YES\n",true,true) is not null,"blocking reload advertisement accepted only when enabled");
                var originControl=LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-SERVER-CONTROL:CAN-BLOCK-RELOAD=YES,PART-HOLD-BACK=0.50000,CAN-SKIP-UNTIL=6.00000\n",true,true);
                Check(originControl is not null && originControl.Contains("CAN-BLOCK-RELOAD=YES,PART-HOLD-BACK=0.50000") && !originControl.Contains("CAN-SKIP-"),"origin delta advertisement removed without enabling delta requests");
                var reload=Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery("?_HLS_msn=12&_HLS_part=2");
                var reloadQuery=new Microsoft.AspNetCore.Http.QueryCollection(reload);
                Check(LiveHlsEndpoints.ReloadQuery(reloadQuery,true,true)=="_HLS_msn=12&_HLS_part=2","canonical blocking reload");
                Check(LiveHlsEndpoints.ReloadQuery(reloadQuery,false,true) is null,"blocking reload disabled");
                Check(LiveHlsEndpoints.ReloadQuery(reloadQuery,true,false) is null,"segment query rejected");
                foreach(var invalid in new[]{"?_HLS_msn=1&_HLS_msn=2","?_HLS_part=2","?_HLS_msn=-1","?_HLS_msn=1&_HLS_skip=YES","?_HLS_msn=01","?_HLS_msn=9223372036854775808"})
                    Check(LiveHlsEndpoints.ReloadQuery(new Microsoft.AspNetCore.Http.QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(invalid)),true,true) is null,"invalid blocking reload rejected");
                Check(LiveHlsEndpoints.Rewrite(lowLatencyManifest.Replace("part1.mp4","https://evil.invalid/part.mp4"),true) is null,"external LL-HLS part rejected");
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-SERVER-CONTROL:CAN-BLOCK-RELOAD=YES\n",true) is null,"unsupported blocking reload rejected");
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-PART:DURATION=0.2,URI=\"part.mp4\",BYTERANGE=\"10@0\"\n",true) is null,"LL-HLS byte range rejected");
                Check(LiveHlsEndpoints.Rewrite("#EXTM3U\n#EXT-X-KEY:METHOD=AES-128,URI=\"key.ts\"\n") is null,"unsupported encryption rejected");
                var authorizationPath=audiencePath+$"/sessions/{audienceId:D}/authorization";
                using(var audienceResponse=await Send(HttpMethod.Get,authorizationPath,2))
                {
                    Check(audienceResponse.StatusCode==HttpStatusCode.OK,"own reservation authorization");
                    using var authJson=JsonDocument.Parse(await audienceResponse.Content.ReadAsStringAsync(ct));
                    Check(authJson.RootElement.GetProperty("reservationAuthorized").GetBoolean() && !authJson.RootElement.GetProperty("deliveryAvailable").GetBoolean(),"no actual delivery grant");
                }
                using(var audienceResponse=await Send(HttpMethod.Get,authorizationPath,1))
                    Check(audienceResponse.StatusCode==HttpStatusCode.NotFound,"foreign reservation authorization denied");
                app.Configuration["LiveStreaming:AudienceQuota:Enforce"]="true";
                using(var audienceResponse=await Send(HttpMethod.Post,audiencePath+"/sessions",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.Forbidden,"expired subscription blocks admission");
                using(var audienceResponse=await Send(HttpMethod.Get,authorizationPath,2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.Forbidden,"expired subscription blocks authorization");
                using(var audienceResponse=await Send(HttpMethod.Put,audiencePath+$"/sessions/{audienceId:D}/heartbeat",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.Forbidden,"expired subscription blocks renewal");
                // Reactivate the existing paid subscription; a one-seat plan must cover all live users.
                await using(var commercialScope=app.Services.CreateAsyncScope())
                {
                    var commercial=commercialScope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                    await commercial.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.TenantSubscription SET EndsUtc={DateTimeOffset.UtcNow.AddDays(1)} WHERE TenantId={tenant} AND Id={subscription}",ct);
                    await commercial.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ServicePlan SET ConcurrentSessions=2 WHERE Id={plan}",ct);
                }
                await db.LivePublisherLeases.Where(x=>x.Id==pilotLease.Value).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                // One seat remains. Two concurrent requests must never both acquire it.
                var contenders=await Task.WhenAll(Send(HttpMethod.Post,audiencePath+"/sessions",1),Send(HttpMethod.Post,audiencePath+"/sessions",2));
                Guid extraAudience=Guid.Empty;
                var extraActor=0;
                try
                {
                    Check(contenders.Count(x=>x.StatusCode==HttpStatusCode.OK)==1 &&
                        contenders.Count(x=>x.StatusCode==HttpStatusCode.Conflict)==1,"concurrent live tenant quota");
                    for(var index=0;index<contenders.Length;index++)
                    {
                        if(contenders[index].StatusCode!=HttpStatusCode.OK)continue;
                        using var extraJson=JsonDocument.Parse(await contenders[index].Content.ReadAsStringAsync(ct));
                        extraAudience=extraJson.RootElement.GetProperty("id").GetGuid();extraActor=index+1;
                    }
                }
                finally{foreach(var contender in contenders)contender.Dispose();}
                await using(var commercialScope=app.Services.CreateAsyncScope())
                {
                    var commercial=commercialScope.ServiceProvider.GetRequiredService<CommercialDbContext>();
                    await commercial.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ServicePlan SET ConcurrentSessions=1 WHERE Id={plan}",ct);
                }
                using(var audienceResponse=await Send(HttpMethod.Put,audiencePath+$"/sessions/{audienceId:D}/heartbeat",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.Conflict,"live quota downgrade blocks renewal");
                using(var audienceResponse=await Send(HttpMethod.Delete,audiencePath+$"/sessions/{extraAudience:D}",extraActor))
                    Check(audienceResponse.StatusCode==HttpStatusCode.NoContent,"live capacity released");
                using(var audienceResponse=await Send(HttpMethod.Put,audiencePath+$"/sessions/{audienceId:D}/heartbeat",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.OK,"remaining live reservation renews");
                app.Configuration["LiveStreaming:AudienceQuota:Enforce"]="false";
                using(var audienceResponse=await Send(HttpMethod.Get,audiencePath+"/summary",1))
                {
                    Check(audienceResponse.StatusCode==HttpStatusCode.OK,"owner audience summary");
                    using var audienceJson=JsonDocument.Parse(await audienceResponse.Content.ReadAsStringAsync(ct));
                    Check(audienceJson.RootElement.GetProperty("activeSessions").GetInt32()==1,"one active reservation");
                }
                using(var audienceResponse=await Send(HttpMethod.Delete,audiencePath+$"/sessions/{audienceId:D}",2))
                    Check(audienceResponse.StatusCode==HttpStatusCode.NoContent,"audience reservation ended");
                using(var runtimeResponse=await Send(HttpMethod.Get,streaming+$"/channels/{liveChannelId:D}/runtime",3))
                    Check(runtimeResponse.StatusCode==HttpStatusCode.NotFound,"foreign runtime denied");
                await db.LivePublisherLeases.Where(x=>x.Id==pilotLease.Value).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow.AddSeconds(-13)),ct);
                Check(!await LiveRuntimeEndpoints.ReadyLeases(db,tenant,DateTimeOffset.UtcNow).AnyAsync(x=>x.ChannelId==liveChannelId,ct),"stale observation offline");

                Check(!await engine.EndAsync(tenant,liveChannelId,pilotLease.Value,1,ct),"unconfirmed external publisher end denied");
                Check(!await LiveFailover.ConfirmDisconnectedAsync(db,tenant,liveChannelId,sourceId,Guid.NewGuid(),1,ct),"unknown disconnected connection denied");
                Check(!await LiveFailover.ConfirmDisconnectedAsync(db,other,liveChannelId,sourceId,connectionId,1,ct),"foreign disconnect denied");
                Check(await LiveFailover.ConfirmDisconnectedAsync(db,tenant,liveChannelId,sourceId,connectionId,1,ct),"confirmed primary disconnect");
                Check(await LiveFailover.ConfirmDisconnectedAsync(db,tenant,liveChannelId,sourceId,connectionId,1,ct),"disconnect idempotent");
                var backupId=Guid.NewGuid();
                db.LiveSourceRows.Add(new LiveSource{Id=backupId,ChannelId=liveChannelId,Protocol="RTMP",EndpointRef="backup",Priority=100,Enabled=true});
                var backupKey=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                db.LiveIngestCredentials.Add(new LiveIngestCredential{TenantId=tenant,ChannelId=liveChannelId,SourceId=backupId,
                    Digest=System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(backupKey)),CreatedUtc=DateTimeOffset.UtcNow,
                    ExpiresUtc=DateTimeOffset.UtcNow.AddDays(1),ActorId=1});
                await db.SaveChangesAsync(ct);
                var backupConnection=Guid.NewGuid();
                var backupLease=await engine.AdmitAsync(tenant,liveChannelId,backupId,1,backupKey,ct,backupConnection);
                Check(backupLease.HasValue,"backup admitted after primary ended");
                Check(await engine.AdmitAsync(tenant,liveChannelId,sourceId,1,pilotKey,ct,Guid.NewGuid()) is null,"backup cannot be preempted by primary reconnect");
                Check(await db.LiveFailoverEvents.AsNoTracking().AnyAsync(x=>x.PublisherLeaseId==backupLease.Value &&
                    x.PreviousPublisherLeaseId==pilotLease.Value && x.Kind=="SourceChanged",ct),"source change event persisted");
                var failoverPath=streaming+$"/channels/{liveChannelId:D}/failover";
                using(var response=await Send(HttpMethod.Get,failoverPath+"/status",1))
                    Check(response.StatusCode==HttpStatusCode.OK,"owner failover status");
                using(var response=await Send(HttpMethod.Get,failoverPath+"/history",3))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign failover history denied");
                await db.LivePublisherLeases.Where(x=>x.Id==backupLease.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                var recoverySession=new LiveAudienceSession{TenantId=tenant,ChannelId=liveChannelId,UserId=2,PublisherLeaseId=pilotLease.Value,
                    StartedUtc=DateTimeOffset.UtcNow,ExpiresUtc=DateTimeOffset.UtcNow.AddSeconds(10)};
                db.LiveAudienceSessions.Add(recoverySession);await db.SaveChangesAsync(ct);
                var recoverPath=audiencePath+$"/sessions/{recoverySession.Id:D}/recover";
                using(var response=await Send(HttpMethod.Post,recoverPath,2))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"audience recovery disabled by default");
                app.Configuration["LiveStreaming:Failover:AudienceRecoveryEnabled"]="true";
                using(var response=await Send(HttpMethod.Post,recoverPath,1))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"foreign audience recovery denied");
                using(var response=await Send(HttpMethod.Post,recoverPath,2))
                    Check(response.StatusCode==HttpStatusCode.OK,"active audience recovered onto backup");
                Check(await db.LiveAudienceSessions.AsNoTracking().AnyAsync(x=>x.Id==recoverySession.Id && x.PublisherLeaseId==backupLease.Value,ct),"audience rebound to backup");
                app.Configuration["LiveStreaming:Failover:AudienceRecoveryEnabled"]="false";
                await db.LiveAudienceSessions.Where(x=>x.Id==recoverySession.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
                Check(await LiveFailover.ConfirmDisconnectedAsync(db,tenant,liveChannelId,sourceId,connectionId,1,ct),"old disconnect retry accepted");
                Check(await db.LivePublisherLeases.AsNoTracking().AnyAsync(x=>x.Id==backupLease.Value && x.EndedUtc==null,ct),"old disconnect cannot end replacement");
                Check(await LiveFailover.ConfirmDisconnectedAsync(db,tenant,liveChannelId,backupId,backupConnection,1,ct),"backup cleanup");

            }
            using(var response=await Send(HttpMethod.Delete,credentialPath,1))
                Check(response.StatusCode==HttpStatusCode.NoContent,"pilot key revoked");
            app.Configuration["LiveStreaming:MediaMtx:Enabled"]="false";
            var channelUpdate=new {title="Live radio updated",description="",mediaKind="Audio",timeZoneId="UTC",posterKey="",enabled=false,
                allowAds=false,dvrSeconds=0,recordingEnabled=false,catchupEnabled=false,maxConcurrentViewers=100,rowVersion=channelVersion};
            using(var r=await Send(HttpMethod.Put,manageChannel,1,channelUpdate))
                Check(r.StatusCode==HttpStatusCode.OK,"owner disables channel");
            using(var r=await Send(HttpMethod.Put,manageChannel,1,channelUpdate))
                Check(r.StatusCode==HttpStatusCode.Conflict,"stale channel version rejected");
            using(var r=await Send(HttpMethod.Get,streaming+"/channels",2))
            {
                Check(r.StatusCode==HttpStatusCode.OK,"audience channel list");
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetArrayLength()==0,"disabled channel hidden");
            }
            // Newly restricted content invalidates an unpinned existing session.
            var regionalSession=await Start();
            await using(var scope=app.Services.CreateAsyncScope())
            {
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.ContentRegionalRight VALUES({tenant},{content},'DE')",ct);
            }
            using(var r=await Send(HttpMethod.Get,catalog+"/"+content.ToString("D"),2,spoof:true))
                Check(r.StatusCode==HttpStatusCode.NotFound,"spoofed country denied");
            using(var r=await Send(HttpMethod.Put,Session(regionalSession)+"/heartbeat",2,spoof:true))
                Check(r.StatusCode==HttpStatusCode.NotFound,"new regional restriction invalidates unpinned session");
            using(var response=await InternalLearning(progressDecision,2,new string('a',64),spoof:true))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS media decision denies raw spoofed country");
            app.Configuration["RegionalAccess:TrustedEdge:Enabled"]="true";
            using(var response=await InternalLearning(progressDecision,2,new string('a',64),"FR"))
                Check(response.StatusCode==HttpStatusCode.NotFound,"LMS media decision denies other region");
            using(var response=await InternalLearning(progressDecision,2,new string('a',64),"DE"))
                Check(response.StatusCode==HttpStatusCode.NoContent,"LMS media decision permits authorized service region");
            app.Configuration["RegionalAccess:TrustedEdge:Enabled"]="false";
        }
        finally{await app.StopAsync(CancellationToken.None);}
    }
    private static async Task CheckLiveDeliveryAsync(WebApplication app,StreamingDbContext db,FixtureLiveOrigin liveOrigin,
        Guid tenant,Guid channelId,Guid sourceId,Guid publisherId,string hlsPath,
        Func<HttpMethod,string,long,Task<HttpResponseMessage>> send,CancellationToken ct)
    {
        static void Check(bool success,string name)
        {if(!success)throw new InvalidOperationException("HTTP fixture failed: "+name);Console.WriteLine("Passed HTTP: "+name);}
        app.Configuration["LiveStreaming:Hls:Origin"]="https://fixture.invalid/";
        app.Configuration["LiveStreaming:Hls:OriginSecret"]=new string('a',64);
        liveOrigin.ExpectedPath=$"/live/{tenant:N}/{channelId:N}/{sourceId:N}/";
        // Refresh observation before delivery tests; no production clock bypass.
        await db.LivePublisherLeases.Where(x=>x.Id==publisherId).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
        using(var mediaResponse=await send(HttpMethod.Get,hlsPath,2))
        {
            Check(mediaResponse.StatusCode==HttpStatusCode.OK && mediaResponse.Headers.CacheControl?.NoStore==true,"authorized live manifest");
            Check((await mediaResponse.Content.ReadAsStringAsync(ct)).Contains("seg1.mp4"),"manifest relative segment");
        }
        var segmentPath=hlsPath.Replace("index.m3u8","seg1.mp4");
        using(var mediaResponse=await send(HttpMethod.Get,segmentPath,2))
            Check(mediaResponse.StatusCode==HttpStatusCode.OK && (await mediaResponse.Content.ReadAsByteArrayAsync(ct)).SequenceEqual(new byte[]{1,2,3,4}),"authorized live segment");
        var budget=app.Services.GetRequiredService<LiveHlsBudget>();
        for(var slot=0;slot<LiveHlsBudget.Maximum;slot++)Check(budget.TryEnter(),"budget slot available");
        try
        {
            using var mediaResponse=await send(HttpMethod.Get,hlsPath,2);
            Check(mediaResponse.StatusCode==HttpStatusCode.TooManyRequests,"live delivery overload rejected");
        }
        finally{for(var slot=0;slot<LiveHlsBudget.Maximum;slot++)budget.Exit();}
        liveOrigin.Oversize=true;
        using(var mediaResponse=await send(HttpMethod.Get,segmentPath,2))
            Check(mediaResponse.StatusCode==HttpStatusCode.BadGateway,"oversized origin response rejected");
        liveOrigin.Oversize=false;
        liveOrigin.BeforeResponse=async ()=>
        {
            await using var revokedScope=app.Services.CreateAsyncScope();
            var revokedDb=revokedScope.ServiceProvider.GetRequiredService<StreamingDbContext>();
            await revokedDb.LivePublisherLeases.Where(x=>x.Id==publisherId)
                .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)null),ct);
        };
        using(var mediaResponse=await send(HttpMethod.Get,segmentPath,2))
            Check(mediaResponse.StatusCode==HttpStatusCode.NotFound,"readiness withdrawn during origin fetch denies delivery");
        liveOrigin.BeforeResponse=null;
        await db.LivePublisherLeases.Where(x=>x.Id==publisherId).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.LastReadyUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);

    }

}

internal sealed class FixtureLiveOrigin:HttpMessageHandler
{
    internal string ExpectedPath="";
    internal bool Oversize;
    internal Func<Task>? BeforeResponse;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri?.AbsolutePath.StartsWith(ExpectedPath,StringComparison.Ordinal)!=true ||
            request.Headers.Authorization?.Scheme!="Basic" ||
            request.Headers.Authorization.Parameter!=Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("kian-reader:"+new string('a',64))))
            throw new InvalidOperationException("Origin scope or credential mismatch");
        if(request.RequestUri.Query.Length==0)
        {
            var redirect=new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location=new Uri(request.RequestUri.AbsolutePath+"?cookieCheck=1",UriKind.Relative);
            redirect.Headers.TryAddWithoutValidation("Set-Cookie","fixture=reader; Path=/; Secure; HttpOnly");
            return redirect;
        }
        if(request.RequestUri.Query!="?cookieCheck=1" ||
            !request.Headers.TryGetValues("Cookie",out var cookies) || !cookies.Contains("fixture=reader"))
            throw new InvalidOperationException("Origin cookie negotiation mismatch");
        if(BeforeResponse is not null)await BeforeResponse();
        var body=request.RequestUri.AbsolutePath.EndsWith(".m3u8",StringComparison.Ordinal)?
            (HttpContent)new StringContent("#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:2,\nseg1.mp4\n"):
            new ByteArrayContent(new byte[]{1,2,3,4});
        if(Oversize)body.Headers.ContentLength=17L*1024*1024;
        return new HttpResponseMessage(HttpStatusCode.OK){Content=body};
    }
}
