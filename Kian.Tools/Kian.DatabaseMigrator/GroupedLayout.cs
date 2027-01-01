#nullable enable
namespace Kian.DatabaseMigrator;

// Version 1 maps each module's reviewed dbo-qualified migration SQL to its own schema.
// Never change these mappings or the compiler for existing grouped journals.
internal static class GroupedLayout
{
    internal static (string Group, string? Schema) For(string context) => context switch
    {
        "AccessControl" => ("Platform", "access_control"),
        "Notifications" => ("Platform", "notifications"),
        "Portal" => ("Platform", "portal"),
        "TenantProfile" => ("Platform", "tenant_profile"),
        "Advertising" => ("Commerce", "advertising"),
        "Commercial" => ("Commerce", "commercial"),
        "Library" => ("Media", "library"),
        "Media" => ("Media", "media"),
        "Streaming" => ("Media", "streaming"),
        "Learning" => ("Learning", "learning"),
        _ => throw new InvalidOperationException("Unknown grouped module.")
    };

    internal static string Compile(string sql, string schema) =>
        sql.Replace("dbo.", schema + ".", StringComparison.OrdinalIgnoreCase);

    internal static string JournalSql(ModulePlan plan, string sql) =>
        plan.Schema is null ? sql : sql.Replace("dbo.KianStagingMigrationJournal",
            plan.Schema + ".KianStagingMigrationJournal", StringComparison.Ordinal);
}
