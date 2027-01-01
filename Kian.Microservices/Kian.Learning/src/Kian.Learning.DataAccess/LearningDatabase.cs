#nullable enable
using System.Data;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kian.Learning.DataAccess;

public static class LearningDatabase
{
    // The standalone host accepts only the verified grouped Learning catalog.
    public static async Task ValidateAsync(string connection, string? prefix, CancellationToken ct = default)
    {
        if (prefix is not { Length: <= 51 } || !prefix.StartsWith("KianStagingGrouped", StringComparison.Ordinal) ||
            !prefix.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            throw new InvalidOperationException("A dedicated grouped staging prefix is required.");
        var expected = prefix + "Learning";
        var settings = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(settings.InitialCatalog, expected, StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(settings.AttachDBFilename) || settings.UserInstance)
            throw new InvalidOperationException("The LMS must use only its dedicated Learning database.");
        const string sql = """
            SET NOCOUNT ON;
            IF DB_NAME() COLLATE Latin1_General_100_BIN2<>@name THROW 51000,'Wrong Learning database',1;
            IF OBJECT_ID(N'dbo.KianGroupedLayout',N'U') IS NULL THROW 51003,'Layout marker missing',1;
            IF NOT EXISTS (SELECT 1 FROM dbo.KianGroupedLayout WHERE LayoutVersion=1 AND DatabaseName COLLATE Latin1_General_100_BIN2=@name)
                THROW 51003,'Layout marker mismatch',1;
            IF OBJECT_ID(N'learning.KianStagingMigrationJournal',N'U') IS NULL THROW 51002,'Learning journal missing',1;
            IF (SELECT COUNT(*) FROM learning.KianStagingMigrationJournal)<>20 OR EXISTS(
                SELECT 1 FROM learning.KianStagingMigrationJournal WHERE Completed=0 OR ContextName COLLATE Latin1_General_100_BIN2<>N'Learning' OR Version NOT BETWEEN 1 AND 20)
                THROW 51004,'Learning migration version mismatch',1;
            """;
        await using var sqlConnection = new SqlConnection(connection);
        await sqlConnection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, sqlConnection) { CommandTimeout = 30 };
        command.Parameters.Add("@name", SqlDbType.NVarChar, 128).Value = expected;
        await command.ExecuteNonQueryAsync(ct);
    }

    public static void Configure(DbContextOptionsBuilder options, string connection)
    {
        options.UseSqlServer(connection).ReplaceService<IModelCustomizer, LearningModelCustomizer>();
    }
}

internal sealed class LearningModelCustomizer : RelationalModelCustomizer
{
    public LearningModelCustomizer(ModelCustomizerDependencies dependencies) : base(dependencies) { }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        if (context is not LearningDbContext) throw new InvalidOperationException("Unexpected LMS context.");
        base.Customize(modelBuilder, context);
        modelBuilder.HasDefaultSchema("learning");
    }
}
