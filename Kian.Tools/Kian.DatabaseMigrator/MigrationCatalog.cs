#nullable enable
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Kian.DatabaseMigrator;

internal sealed record Migration(int Version, string FileName, string Digest, IReadOnlyList<string> Batches);
internal sealed record ModulePlan(string Context, string Database, IReadOnlyList<Migration> Migrations);

internal static partial class MigrationCatalog
{
    private static readonly string[] Contexts =
    [
        "AccessControl", "Advertising", "Commercial", "Learning", "Library",
        "Media", "Notifications", "Portal", "Streaming", "TenantProfile"
    ];

    [GeneratedRegex(@"\AKianStaging[A-Za-z0-9_]{0,40}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PrefixPattern();

    [GeneratedRegex(@"\A[0-9]{3}_[A-Za-z0-9_-]+\.sql\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex FilePattern();

    internal static IReadOnlyList<ModulePlan> Read(string prefix)
    {
        if (!PrefixPattern().IsMatch(prefix))
            throw new InvalidOperationException("Choose a dedicated KianStaging-prefixed database set.");
        var assembly = typeof(MigrationCatalog).Assembly;
        return Contexts.Select(context => ReadModule(assembly, context, prefix)).ToArray();
    }

    private static ModulePlan ReadModule(Assembly assembly, string context, string prefix)
    {
        var resourcePrefix = $"Kian.Migrations.{context}.";
        var files = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(resourcePrefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).ToArray();
        if (files.Length == 0)
            throw new InvalidOperationException($"No migrations embedded for {context}.");
        var result = new List<Migration>(files.Length);
        foreach (var resource in files)
        {
            var name = resource[resourcePrefix.Length..];
            if (!FilePattern().IsMatch(name) ||
                int.Parse(name.AsSpan(0, 3), CultureInfo.InvariantCulture) != result.Count + 1)
                throw new InvalidOperationException($"Invalid migration sequence for {context}.");
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("Embedded migration not found.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.ToArray();
            var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            var batches = SqlBatches.Split(text);
            if (batches.Count == 0)
                throw new InvalidOperationException($"Empty migration: {context}/{name}.");
            result.Add(new Migration(result.Count + 1, name, digest, batches));
        }
        return new ModulePlan(context, prefix + context, result);
    }
}
