using System.Data;
using Microsoft.Data.SqlClient;

namespace Kian.DatabaseMigrator;

internal static class DatabaseMigrationRunner
{
    private const string SessionSettings = """
        SET NOCOUNT ON; SET XACT_ABORT ON; SET IMPLICIT_TRANSACTIONS OFF;
        SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON;
        SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON;
        SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;
        """;

    internal static async Task ApplyAsync(SqlConnectionStringBuilder settings, IReadOnlyList<ModulePlan> modules)
    {
        foreach (var plan in modules)
        {
            Console.WriteLine($"Checking {plan.Context} ({plan.Database}).");
            await EnsureDatabaseAsync(settings, plan.Database);
            await ApplyModuleAsync(settings, plan);
        }
    }

    private static async Task EnsureDatabaseAsync(SqlConnectionStringBuilder settings, string database)
    {
        await using var connection = OpenFor(settings, "master");
        await connection.OpenAsync();
        await LockAsync(connection, "KianStagingDatabaseCreation");
        const string create = """
            IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'master'
                THROW 51000, 'Wrong database', 1;
            IF DB_ID(@name) IS NULL
            BEGIN
                DECLARE @sql nvarchar(300) = N'CREATE DATABASE ' + QUOTENAME(@name);
                EXEC sys.sp_executesql @sql;
            END;
            """;
        await using var command = Command(connection, create);
        command.Parameters.Add("@name", SqlDbType.NVarChar, 128).Value = database;
        await command.ExecuteNonQueryAsync();
        // The non-pooled connection releases the session lock even on failure.
    }

    private static async Task ApplyModuleAsync(SqlConnectionStringBuilder settings, ModulePlan plan)
    {
        await using var connection = OpenFor(settings, plan.Database);
        await connection.OpenAsync();
        await LockAsync(connection, "KianStagingMigration");
        await ExecuteAsync(connection, SessionSettings);
        if (plan.Schema is null)
            await InitializeJournalAsync(connection, plan.Database);
        else
            await InitializeGroupedJournalAsync(connection, plan);
        var current = await VerifyJournalAsync(connection, plan);
        foreach (var migration in plan.Migrations.Skip(current))
        {
            Console.WriteLine($"{plan.Context}: applying {migration.FileName}");
            await ExecuteAsync(connection, SessionSettings);
            await InsertPendingAsync(connection, plan, migration);
            // Each script is pre-parsed and hashed BEFORE any SQL writes.
            // A failed or interrupted script leaves a committed pending row.
            foreach (var batch in migration.Batches)
                await ExecuteAsync(connection, batch);
            await MarkCompletedAsync(connection, plan, migration.Version);
        }
        if (await VerifyJournalAsync(connection, plan) != plan.Migrations.Count)
            throw new InvalidOperationException($"Incomplete journal for {plan.Context}.");
        Console.WriteLine($"{plan.Context}: {plan.Migrations.Count} verified.");
    }

    private static SqlConnection OpenFor(SqlConnectionStringBuilder settings, string database)
    {
        var copy = new SqlConnectionStringBuilder(settings.ConnectionString) { InitialCatalog = database };
        return new SqlConnection(copy.ConnectionString);
    }

    private static async Task LockAsync(SqlConnection connection, string resource)
    {
        const string sql = """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource=@resource, @LockMode='Exclusive',
                @LockOwner='Session', @LockTimeout=10000;
            IF @result < 0 THROW 51001, 'Migration lock unavailable', 1;
            """;
        await using var command = Command(connection, sql);
        command.Parameters.Add("@resource", SqlDbType.NVarChar, 255).Value = resource;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InitializeJournalAsync(SqlConnection connection, string database)
    {
        const string sql = """
            IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> @database
                THROW 51000, 'Wrong database', 1;
            IF OBJECT_ID(N'dbo.KianStagingMigrationJournal',N'U') IS NULL
            BEGIN
                IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND type IN ('U','V','P','FN','IF','TF','SN','SO'))
                    THROW 51002, 'Unjournaled database is not empty', 1;
                CREATE TABLE dbo.KianStagingMigrationJournal (
                    ContextName nvarchar(64) NOT NULL, Version int NOT NULL PRIMARY KEY,
                    FileName nvarchar(260) NOT NULL, Digest char(64) NOT NULL,
                    Completed bit NOT NULL, StartedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    CompletedUtc datetime2 NULL);
            END;
            """;
        await using var command = Command(connection, sql);
        command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = database;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InitializeGroupedJournalAsync(SqlConnection connection, ModulePlan plan)
    {
        // The database-wide session lock serializes this operation for all module schemas.
        const string sql = """
            IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> @database
                THROW 51000, 'Wrong database', 1;
            IF OBJECT_ID(N'dbo.KianGroupedLayout',N'U') IS NULL
            BEGIN
                IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND type IN ('U','V','P','FN','IF','TF','SN','SO'))
                    THROW 51002, 'Unmarked grouped database is not empty', 1;
                CREATE TABLE dbo.KianGroupedLayout (LayoutVersion int NOT NULL PRIMARY KEY, DatabaseName sysname NOT NULL);
                INSERT dbo.KianGroupedLayout VALUES (1, @database);
            END;
            IF NOT EXISTS(SELECT 1 FROM dbo.KianGroupedLayout WHERE LayoutVersion=1 AND DatabaseName COLLATE Latin1_General_100_BIN2=@database)
                THROW 51003, 'Grouped layout marker mismatch', 1;
            IF SCHEMA_ID(@schema) IS NULL
            BEGIN
                DECLARE @createSchema nvarchar(300) = N'CREATE SCHEMA ' + QUOTENAME(@schema) + N' AUTHORIZATION dbo';
                EXEC sys.sp_executesql @createSchema;
            END;
            IF OBJECT_ID(QUOTENAME(@schema)+N'.KianStagingMigrationJournal',N'U') IS NULL
            BEGIN
                IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND schema_id=SCHEMA_ID(@schema))
                    THROW 51002, 'Unjournaled grouped schema is not empty', 1;
                DECLARE @createJournal nvarchar(max) = N'CREATE TABLE ' + QUOTENAME(@schema) + N'.KianStagingMigrationJournal (
                    ContextName nvarchar(64) NOT NULL, Version int NOT NULL PRIMARY KEY,
                    FileName nvarchar(260) NOT NULL, Digest char(64) NOT NULL,
                    Completed bit NOT NULL, StartedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    CompletedUtc datetime2 NULL);';
                EXEC sys.sp_executesql @createJournal;
            END;
            """;
        await using var command = Command(connection, sql);
        command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = plan.Database;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = plan.Schema;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> VerifyJournalAsync(SqlConnection connection, ModulePlan plan)
    {
        const string sql = "SELECT ContextName, Version, FileName, Digest, Completed FROM dbo.KianStagingMigrationJournal ORDER BY Version;";
        await using var command = Command(connection, GroupedLayout.JournalSql(plan, sql));
        await using var reader = await command.ExecuteReaderAsync();
        var index = 0;
        while (await reader.ReadAsync())
        {
            if (index >= plan.Migrations.Count)
                throw new InvalidOperationException($"Unknown journal version for {plan.Context}.");
            var migration = plan.Migrations[index++];
            if (!reader.GetBoolean(4) || reader.GetInt32(1) != migration.Version ||
                !string.Equals(reader.GetString(0), plan.Context, StringComparison.Ordinal) ||
                !string.Equals(reader.GetString(2), migration.FileName, StringComparison.Ordinal) ||
                !string.Equals(reader.GetString(3), migration.Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Journal mismatch or incomplete migration for {plan.Context}; manual review required.");
        }
        return index;
    }

    private static async Task InsertPendingAsync(SqlConnection connection, ModulePlan plan, Migration migration)
    {
        const string sql = """
            IF @@TRANCOUNT <> 0 THROW 51008, 'Open transaction before migration', 1;
            INSERT dbo.KianStagingMigrationJournal(ContextName, Version, FileName, Digest, Completed)
            VALUES(@context, @version, @file, @digest, 0);
            """;
        await using var command = Command(connection, GroupedLayout.JournalSql(plan, sql));
        command.Parameters.Add("@context", SqlDbType.NVarChar, 64).Value = plan.Context;
        command.Parameters.Add("@version", SqlDbType.Int).Value = migration.Version;
        command.Parameters.Add("@file", SqlDbType.NVarChar, 260).Value = migration.FileName;
        command.Parameters.Add("@digest", SqlDbType.Char, 64).Value = migration.Digest;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task MarkCompletedAsync(SqlConnection connection, ModulePlan plan, int version)
    {
        const string sql = """
            IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> @database
                THROW 51000, 'Wrong database', 1;
            IF @@TRANCOUNT <> 0 OR (2 & @@OPTIONS) <> 0 THROW 51008, 'Unclosed or implicit migration transaction', 1;
            UPDATE dbo.KianStagingMigrationJournal SET Completed=1, CompletedUtc=SYSUTCDATETIME()
                WHERE Version=@version AND Completed=0;
            IF @@ROWCOUNT<>1 THROW 51009, 'Journal update failed', 1;
            """;
        await using var command = Command(connection, GroupedLayout.JournalSql(plan, sql));
        command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = plan.Database;
        command.Parameters.Add("@version", SqlDbType.Int).Value = version;
        await command.ExecuteNonQueryAsync();
    }

    // Text is either a compile-time statement or a reviewed compiled-in migration.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Only static statements and embedded, reviewed migrations; all external values are parameters.")]
    private static SqlCommand Command(SqlConnection connection, string sql) => new(sql, connection) { CommandTimeout = 120 };

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = Command(connection, sql);
        await command.ExecuteNonQueryAsync();
    }
}
