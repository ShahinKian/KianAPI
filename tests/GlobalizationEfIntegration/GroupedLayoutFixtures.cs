#nullable enable
using Kian.InternetRadio.DataAccess.Context;
using Kian.Learning.DataAccess;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

internal static class GroupedLayoutFixtures
{
    internal static async Task RunAsync()
    {
        const string prefix = "KianStagingGroupedFixture";
        var baseConnection = Environment.GetEnvironmentVariable("KIAN_MIGRATOR_CONNECTION")
            ?? throw new InvalidOperationException("Fixture connection missing.");
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["DatabaseLayout:Mode"] = "Grouped",
            ["DatabaseLayout:Prefix"] = prefix
        };
        string Connect(string key, string group)
        {
            var connection = new SqlConnectionStringBuilder(baseConnection) { InitialCatalog = prefix + group }.ConnectionString;
            values["ConnectionStrings:" + key] = connection;
            return connection;
        }
        var platform = Connect("DefaultConnection", "Platform");
        var access = Connect("AccessControl", "Platform");
        var notifications = Connect("Notifications", "Platform");
        var portal = Connect("Portal", "Platform");
        var profile = Connect("TenantProfile", "Platform");
        var advertising = Connect("Advertising", "Commerce");
        var commercial = Connect("Commercial", "Commerce");
        var library = Connect("Library", "Media");
        var media = Connect("Media", "Media");
        var streaming = Connect("Streaming", "Media");
        var learning = Connect("Learning", "Learning");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var legacy = new ConfigurationBuilder().Build();
        await ModuleDatabaseLayout.ValidateAllAsync(configuration);
        DbContextOptions<T> Options<T>(string connection, IConfiguration config) where T : DbContext
        {
            var options = new DbContextOptionsBuilder<T>();
            ModuleDatabaseLayout.ConfigureSqlServer(options, connection, config);
            return options.Options;
        }

        // Exercise both model cache modes in the same process, then actual SQL against all ten schemas.
        await using var legacyLibrary = new LibraryDbContext(Options<LibraryDbContext>(library, legacy));
        Check(legacyLibrary.Model.GetDefaultSchema() is null or "dbo", "legacy model");
        await using var lib = new LibraryDbContext(Options<LibraryDbContext>(library, configuration));
        CheckSchema(lib, "library");
        await using var acc = new AccessControlDbContext(Options<AccessControlDbContext>(access, configuration));
        CheckSchema(acc, "access_control");
        await using var inbox = new NotificationDbContext(Options<NotificationDbContext>(notifications, configuration));
        CheckSchema(inbox, "notifications");
        await using var por = new PortalDbContext(Options<PortalDbContext>(portal, configuration));
        CheckSchema(por, "portal");
        await using var pro = new TenantProfileDbContext(Options<TenantProfileDbContext>(profile, configuration));
        CheckSchema(pro, "tenant_profile");
        await using var ad = new AdvertisingDbContext(Options<AdvertisingDbContext>(advertising, configuration));
        CheckSchema(ad, "advertising");
        await using var com = new CommercialDbContext(Options<CommercialDbContext>(commercial, configuration));
        CheckSchema(com, "commercial");
        await using var med = new MediaAssetDbContext(Options<MediaAssetDbContext>(media, configuration));
        CheckSchema(med, "media");
        await using var str = new StreamingDbContext(Options<StreamingDbContext>(streaming, configuration));
        CheckSchema(str, "streaming");
        await using var lms = new LearningDbContext(Options<LearningDbContext>(learning, configuration));
        CheckSchema(lms, "learning");

        _ = await lib.ContentTranslations.AnyAsync();
        _ = await acc.Roles.AnyAsync();
        _ = await inbox.Inbox.AnyAsync();
        _ = await por.Portals.AnyAsync();
        _ = await pro.PlaybackPreferences.AnyAsync();
        _ = await ad.AdvertisingPolicyRows.AnyAsync();
        _ = await com.PaymentIntents.AnyAsync();
        _ = await med.ColdTransitions.AnyAsync();
        _ = await str.LiveFailoverEvents.AnyAsync();
        _ = await lms.Courses.AnyAsync();
        await LearningDatabase.ValidateAsync(learning, prefix);
        var standaloneOptions = new DbContextOptionsBuilder<LearningDbContext>();
        LearningDatabase.Configure(standaloneOptions, learning);
        await using var standaloneLms = new LearningDbContext(standaloneOptions.Options);
        CheckSchema(standaloneLms, "learning");
        _ = await standaloneLms.Courses.AnyAsync();
        await RejectAsync(() => LearningDatabase.ValidateAsync(library, prefix), "standalone LMS cannot use Media DB");
        await using var legacyAgain = new LibraryDbContext(Options<LibraryDbContext>(library, legacy));
        Check(legacyAgain.Model.GetDefaultSchema() is null or "dbo", "legacy cache after grouped model");

        // Base Radio migrations must live in dbo without touching names in module schemas.
        await using var radio = new RadioDbContext(new DbContextOptionsBuilder<RadioDbContext>().UseSqlServer(platform).Options);
        await radio.Database.MigrateAsync();
        _ = await radio.ProgramTypes.AnyAsync();
        await ModuleDatabaseLayout.ValidateAllAsync(configuration);

        var wrong = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        wrong["ConnectionStrings:Library"] = learning;
        await RejectAsync(() => ModuleDatabaseLayout.ValidateAllAsync(wrong), "wrong physical database");
        var disabled = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        disabled["DatabaseLayout:Mode"] = "Legacy";
        await RejectAsync(() => ModuleDatabaseLayout.ValidateAllAsync(disabled), "grouped target without grouped mode");
        Console.WriteLine("Grouped runtime schema and database fixtures passed.");
    }

    private static void CheckSchema(DbContext context, string schema)
    {
        Check(context.Model.GetDefaultSchema() == schema, schema + " default schema");
        Check(context.Model.GetEntityTypes().Where(entity => entity.GetTableName() is not null)
            .All(entity => entity.GetSchema() == schema), schema + " mapped tables");
    }

    private static void Check(bool valid, string name)
    {
        if (!valid) throw new InvalidOperationException("Grouped runtime fixture failed: " + name);
    }

    private static async Task RejectAsync(Func<Task> action, string name)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Grouped runtime fixture failed to reject: " + name);
    }
}
