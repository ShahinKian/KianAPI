namespace Kian.DatabaseMigrator;

internal static class MigratorSelfTest
{
    internal static void Run(IReadOnlyList<ModulePlan> modules)
    {
        Check(modules.Count == 10 && modules.All(m => m.Migrations.Count > 0), "module inventory");
        Check(modules.All(m => m.Migrations.All(x => x.Digest.Length == 64 && x.Batches.Count > 0)), "hashes and batches");
        Check(SqlBatches.Split("SELECT 1;\nGO\nSELECT 2;\nGO -- end").Count == 2, "GO");
        Check(SqlBatches.Split("SELECT N'a\nGO\nb';\nGO\nSELECT 2;").Count == 2, "GO inside string");
        Check(SqlBatches.Split("/*\nGO\n/* nested */\n*/\nSELECT 1;\nGO").Count == 1, "GO inside comment");
        Check(SqlBatches.Split("SELECT [a]]b], N'a''b';\nGO").Count == 1, "escaped quote");
        Check(SqlBatches.Split("SELECT 1; -- /* ' [\nGO\nSELECT 2;").Count == 2, "line comment");
        Check(SqlBatches.Split("/* outer /* inner */ */\nSELECT \"a\"\"b\";\nGO").Count == 1, "nested comment and double quote");
        Check(SqlBatches.Split("SELECT N'a''\nGO\nb';\nGO\nSELECT 2;").Count == 2, "escaped multiline string");
        Reject(() => SqlBatches.Split("GO 5"), "GO repeat");
        Reject(() => SqlBatches.Split(":r other.sql"), "SQLCMD include");
        Reject(() => SqlBatches.Split("USE master"), "database switch");
        Reject(() => SqlBatches.Split("SELECT N'unterminated"), "unclosed quote");
        Reject(() => MigrationCatalog.Read("master"), "unsafe prefix");
        Reject(() => MigratorOptions.Parse(["--apply"]), "missing explicit confirmation");
        Reject(() => MigratorOptions.Parse(["--apply", "--confirm-prefix", "Other"]), "wrong confirmation");
        Check(MigratorOptions.Parse(["--apply", "--confirm-prefix", "KianStagingLocal"]).Apply, "explicit apply");
        var legacy = MigrationCatalog.Read("KianStagingSelfTest");
        var grouped = MigrationCatalog.Read("KianStagingGroupedSelfTest", grouped: true);
        Check(grouped.Select(x => x.Database).Distinct(StringComparer.Ordinal).Count() == 4, "four module databases");
        Check(grouped.Select(x => x.Schema).Distinct(StringComparer.Ordinal).Count() == 10, "ten distinct module schemas");
        Check(grouped.Zip(legacy).All(pair => pair.First.Context == pair.Second.Context &&
            pair.First.Migrations.Count == pair.Second.Migrations.Count), "inventory unchanged");
        Check(grouped.All(module => module.Migrations.All(migration => migration.Batches.All(batch =>
            !batch.Contains("dbo.", StringComparison.OrdinalIgnoreCase)))), "schema-qualified compiled SQL");
        Check(GroupedLayout.Compile("SELECT OBJECT_ID('dbo.Sample');", "learning") ==
            "SELECT OBJECT_ID('learning.Sample');", "dynamic SQL schema");
        Reject(() => MigrationCatalog.Read("KianStagingLocal", grouped: true), "grouped requires separate prefix");
        Reject(() => MigrationCatalog.Read("KianStagingGroupedLocal"), "legacy cannot target grouped databases");
    }

    private static void Check(bool valid, string label)
    {
        if (!valid) throw new InvalidOperationException($"Self-test failed: {label}.");
    }

    private static void Reject(Action action, string label)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException($"Self-test failed to reject: {label}.");
    }
}
