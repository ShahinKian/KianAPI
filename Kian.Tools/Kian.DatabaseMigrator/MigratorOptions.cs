#nullable enable
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Kian.DatabaseMigrator;

internal sealed partial record MigratorOptions(string Prefix, bool Apply, bool AllowRemote, bool TrustCertificate, bool SelfTest, bool Help, bool Grouped)
{
    internal static MigratorOptions Parse(string[] args)
    {
        var prefix = "KianStagingLocal";
        string? confirmation = null;
        var flags = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!flags.Add(arg))
                throw new InvalidOperationException("Duplicate option.");
            switch (arg)
            {
                case "--prefix": prefix = Value(args, ref i); break;
                case "--confirm-prefix": confirmation = Value(args, ref i); break;
                case "--grouped":
                case "--apply":
                case "--allow-remote":
                case "--trust-server-certificate":
                case "--self-test":
                case "--help": break;
                default: throw new InvalidOperationException("Unknown option. Use --help.");
            }
        }
        var apply = flags.Contains("--apply");
        var selfTest = flags.Contains("--self-test");
        if (apply && (!string.Equals(prefix, confirmation, StringComparison.Ordinal) || selfTest))
            throw new InvalidOperationException("Apply requires an exact --confirm-prefix and cannot be combined with --self-test.");
        if (!apply && confirmation is not null)
            throw new InvalidOperationException("Confirmation is only valid with --apply.");
        return new(prefix, apply, flags.Contains("--allow-remote"), flags.Contains("--trust-server-certificate"), selfTest, flags.Contains("--help"), flags.Contains("--grouped"));
    }

    private static string Value(string[] args, ref int index)
    {
        if (++index >= args.Length || args[index].StartsWith("--", StringComparison.Ordinal))
            throw new InvalidOperationException("Missing option value.");
        return args[index];
    }

    [GeneratedRegex(@"^(?:tcp:)?(?:localhost|127\.0\.0\.1|\.|\(local\)|\(localdb\))(?:\\[A-Za-z0-9_]+|,\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LocalServerPattern();

    internal SqlConnectionStringBuilder CreateConnection()
    {
        var value = Environment.GetEnvironmentVariable("KIAN_MIGRATOR_CONNECTION")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("Set KIAN_MIGRATOR_CONNECTION securely in the process environment.");
        var builder = new SqlConnectionStringBuilder(value);
        if (string.IsNullOrWhiteSpace(builder.DataSource) || !string.IsNullOrEmpty(builder.AttachDBFilename) ||
            builder.UserInstance || !string.IsNullOrEmpty(builder.FailoverPartner))
            throw new InvalidOperationException("Unsupported SQL connection target.");
        var local = LocalServerPattern().IsMatch(builder.DataSource) ||
            Regex.IsMatch(builder.DataSource, @"^" + Regex.Escape(Environment.MachineName) + @"(?:\\[A-Za-z0-9_]+|,\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!local && !AllowRemote)
            throw new InvalidOperationException("Non-local SQL requires explicit --allow-remote (for example a Docker SQL service).");
        if (TrustCertificate)
            Console.WriteLine("Warning: SQL certificate verification disabled. Use only in an isolated development environment.");
        builder.Encrypt = SqlConnectionEncryptOption.Mandatory;
        builder.TrustServerCertificate = TrustCertificate;
        builder.Pooling = false;
        builder.ConnectRetryCount = 0;
        builder.ConnectTimeout = 15;
        builder.MultipleActiveResultSets = false;
        builder.Enlist = false;
        return builder;
    }
}
