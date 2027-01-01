#nullable enable
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Kian.InternetRadio.DataAccess.Platform;

/// <summary>Opt-in grouped SQL layout; legacy registrations retain their existing dbo mappings.</summary>
public static class ModuleDatabaseLayout
{
    private sealed record Module(Type Context, string Key, string Group, string Schema, int Migrations);

    // Must match the native migration catalog. The SQL integration fixture verifies the entire inventory.
    private static readonly Module[] Modules =
    [
        new(typeof(AccessControlDbContext), "AccessControl", "Platform", "access_control", 1),
        new(typeof(AdvertisingDbContext), "Advertising", "Commerce", "advertising", 2),
        new(typeof(CommercialDbContext), "Commercial", "Commerce", "commercial", 7),
        new(typeof(LearningDbContext), "Learning", "Learning", "learning", 20),
        new(typeof(LibraryDbContext), "Library", "Media", "library", 38),
        new(typeof(MediaAssetDbContext), "Media", "Media", "media", 42),
        new(typeof(NotificationDbContext), "Notifications", "Platform", "notifications", 1),
        new(typeof(PortalDbContext), "Portal", "Platform", "portal", 1),
        new(typeof(StreamingDbContext), "Streaming", "Media", "streaming", 18),
        new(typeof(TenantProfileDbContext), "TenantProfile", "Platform", "tenant_profile", 4)
    ];

    public static bool IsGrouped(IConfiguration configuration) => configuration["DatabaseLayout:Mode"] switch
    {
        null or "" or "Legacy" => false,
        "Grouped" => true,
        _ => throw new InvalidOperationException("DatabaseLayout:Mode must be Legacy or Grouped.")
    };

    internal static string SchemaFor(Type context) =>
        Modules.Single(module => module.Context == context).Schema;

    public static void ConfigureSqlServer(DbContextOptionsBuilder options, string connection, IConfiguration configuration)
    {
        options.UseSqlServer(connection);
        if (IsGrouped(configuration))
            options.ReplaceService<IModelCustomizer, GroupedModuleModelCustomizer>();
    }

    public static async Task ValidateAllAsync(IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var keys = Modules.Select(module => module.Key).Append("DefaultConnection").ToArray();
        await ValidateAsync(configuration, keys, requireAll: true, cancellationToken);
    }

    public static async Task ValidateAsync(IConfiguration configuration, IReadOnlyList<string> keys,
        bool requireAll = false, CancellationToken cancellationToken = default)
    {
        var grouped = IsGrouped(configuration);
        var prefix = configuration["DatabaseLayout:Prefix"];
        if (grouped && !ValidPrefix(prefix))
            throw new InvalidOperationException("Grouped layout requires a dedicated KianStagingGrouped database prefix.");

        var servers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var connection = configuration.GetConnectionString(key);
            if (string.IsNullOrWhiteSpace(connection))
            {
                if (grouped && requireAll)
                    throw new InvalidOperationException($"Grouped layout requires ConnectionStrings:{key}.");
                continue;
            }
            var settings = new SqlConnectionStringBuilder(connection);
            if (!grouped)
            {
                if (settings.InitialCatalog.StartsWith("KianStagingGrouped", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Grouped databases require DatabaseLayout:Mode=Grouped.");
                continue;
            }

            var module = Modules.SingleOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
            if (module is null && !string.Equals(key, "DefaultConnection", StringComparison.Ordinal))
                throw new InvalidOperationException("Unknown module connection.");
            var expected = prefix + (module?.Group ?? "Platform");
            if (!string.Equals(settings.InitialCatalog, expected, StringComparison.Ordinal) ||
                !string.IsNullOrEmpty(settings.AttachDBFilename) || settings.UserInstance)
                throw new InvalidOperationException($"Grouped layout connection {key} must target {expected}.");
            if (servers.TryGetValue(expected, out var server) &&
                !string.Equals(server, settings.DataSource, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Connections for {expected} must target the same SQL Server.");
            servers[expected] = settings.DataSource;
            await VerifyAsync(connection, expected, module, cancellationToken);
        }
    }

    private static bool ValidPrefix(string? prefix) =>
        prefix is { Length: <= 51 } && prefix.StartsWith("KianStagingGrouped", StringComparison.Ordinal) &&
        prefix.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static async Task VerifyAsync(string connection, string database, Module? module, CancellationToken cancellationToken)
    {
        const string sql = """
            SET NOCOUNT ON;
            IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> @database
                THROW 51000, 'Wrong grouped database', 1;
            IF OBJECT_ID(N'dbo.KianGroupedLayout', N'U') IS NULL
                THROW 51003, 'Grouped layout marker missing', 1;
            IF NOT EXISTS(SELECT 1 FROM dbo.KianGroupedLayout WHERE LayoutVersion=1 AND DatabaseName COLLATE Latin1_General_100_BIN2=@database)
                THROW 51003, 'Grouped layout marker mismatch', 1;
            IF @schema <> N''
            BEGIN
                IF OBJECT_ID(QUOTENAME(@schema)+N'.KianStagingMigrationJournal', N'U') IS NULL
                    THROW 51002, 'Grouped module journal missing', 1;
                DECLARE @check nvarchar(max) = N'IF (SELECT COUNT(*) FROM ' + QUOTENAME(@schema) + N'.KianStagingMigrationJournal)<>@count
                    OR EXISTS(SELECT 1 FROM ' + QUOTENAME(@schema) + N'.KianStagingMigrationJournal
                        WHERE Completed=0 OR ContextName COLLATE Latin1_General_100_BIN2<>@context OR Version NOT BETWEEN 1 AND @count)
                    THROW 51004, ''Grouped module migration version mismatch'', 1;';
                EXEC sys.sp_executesql @check, N'@count int, @context nvarchar(64)', @count, @context;
            END;
            """;
        await using var sqlConnection = new SqlConnection(connection);
        await sqlConnection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, sqlConnection) { CommandTimeout = 30 };
        command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = database;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = module?.Schema ?? string.Empty;
        command.Parameters.Add("@context", SqlDbType.NVarChar, 64).Value = module?.Key ?? string.Empty;
        command.Parameters.Add("@count", SqlDbType.Int).Value = module?.Migrations ?? 0;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
