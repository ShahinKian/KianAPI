using Kian.InternetRadio.Api.Platform;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

if (args.Contains("--grouped", StringComparer.Ordinal))
{
    await GroupedLayoutFixtures.RunAsync();
    return;
}

var connection=Environment.GetEnvironmentVariable("KIAN_EF_FIXTURE_CONNECTION")
    ?? throw new InvalidOperationException("Fixture connection required.");
using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct=timeout.Token;
await using var db=new LibraryDbContext(new DbContextOptionsBuilder<LibraryDbContext>().UseSqlServer(connection).Options);
await using var tx=await db.Database.BeginTransactionAsync(ct);
var tenant=Guid.NewGuid();var other=Guid.NewGuid();var center=Guid.NewGuid();
var restricted=Guid.NewGuid();var unrestricted=Guid.NewGuid();var foreign=Guid.NewGuid();
var now=DateTimeOffset.UtcNow;
async Task Seed(Guid owner,Guid content,string title)
{
    await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.LibraryContent(Id,TenantId,Title,Description,Kind,Structure,MediaKind,Language,Status,CreatedUtc)
VALUES({content},{owner},{title},N'',N'Program',N'Single',N'Video',N'fa',N'Published',{now})",ct);
    await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.LibraryPublication(Id,TenantId,ContentId,CenterId,StartUtc,Enabled)
VALUES({Guid.NewGuid()},{owner},{content},{center},{now.AddMinutes(-5)},1)",ct);
    await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.ContentRights(TenantId,ContentId,RightsHolder,LicenseReference,ValidFromUtc,ValidUntilUtc,AllowOnDemand,AllowLinear,AllowAdvertising)
VALUES({owner},{content},N'Fixture',N'Fixture',{now.AddMinutes(-5)},{now.AddDays(1)},1,0,0)",ct);
}
await Seed(tenant,restricted,"Original restricted");
await Seed(tenant,unrestricted,"Original unrestricted");
await Seed(other,foreign,"Foreign");
await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.ContentRegionalRight VALUES({tenant},{restricted},'DE')",ct);
await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT dbo.LibraryContentTranslation(TenantId,ContentId,Culture,Title,Description,SeoTitle,SeoDescription,UpdatedUtc)
VALUES({tenant},{restricted},'de',N'Prüfung',N'',N'',N'',{now}),({tenant},{restricted},'fa-IR',N'آزمایش',N'',N'',N'',{now})",ct);
static void Check(bool success,string name)
{
    if(!success)throw new InvalidOperationException("EF fixture failed: "+name);
    Console.WriteLine("Passed: "+name);
}
async Task<Guid[]> Visible(string? country)=>await OnDemandCatalogEndpoints.Available(db,tenant,center,now,country).Select(x=>x.Id).ToArrayAsync(ct);
Check((await Visible(null)).SequenceEqual([unrestricted]),"unknown country denied");
Check((await Visible("US")).SequenceEqual([unrestricted]),"wrong country denied");
Check((await Visible("DE")).ToHashSet().SetEquals([restricted,unrestricted]),"matching region and tenant isolation");
Check(!await OnDemandCatalogEndpoints.Available(db,tenant,Guid.NewGuid(),now,"DE").AnyAsync(ct),"wrong center denied");
var http=new DefaultHttpContext();
http.Items["Kian.ResolvedCulture"]="de-DE";
var query=LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,now,"DE"),http);
var search=await query.Where(x=>x.Title.Contains("Prüfung")).OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)
    .Skip(0).Take(2).Select(x=>new {x.Id,x.Title,x.Language,x.TranslationCulture}).ToListAsync(ct);
Check(search.Count==1 && search[0].Id==restricted && search[0].TranslationCulture=="de" && search[0].Language=="fa","localized search and parent fallback");
http.Items["Kian.ResolvedCulture"]="fa-IR";
var exact=await LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,now,"DE"),http)
    .Where(x=>x.Id==restricted).Select(x=>new {x.Title,x.TranslationCulture}).SingleAsync(ct);
Check(exact.Title=="آزمایش" && exact.TranslationCulture=="fa-IR","exact Unicode translation");
http.Items["Kian.ResolvedCulture"]="en-US";
var fallback=await LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,now,"DE"),http)
    .Where(x=>x.Id==restricted).Select(x=>new {x.Title,x.TranslationCulture}).SingleAsync(ct);
Check(fallback.Title=="Original restricted" && fallback.TranslationCulture is null,"original fallback");
Check(await PlaybackAccess.IsPublishedAsync(db,tenant,center,restricted,now,ct,"DE"),"playback matching region");
Check(!await PlaybackAccess.IsPublishedAsync(db,tenant,center,restricted,now,ct),"playback unknown region");
await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ContentRights SET AllowOnDemand=0 WHERE TenantId={tenant} AND ContentId={restricted}",ct);
Check((await Visible("DE")).SequenceEqual([unrestricted]),"rights revocation");
await tx.RollbackAsync(ct);
Console.WriteLine("Globalization EF SQL fixtures passed.");
await HttpFixtures.RunAsync(connection);
