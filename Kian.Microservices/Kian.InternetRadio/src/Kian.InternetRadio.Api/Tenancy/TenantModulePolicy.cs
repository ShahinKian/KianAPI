#nullable enable
namespace Kian.InternetRadio.Api.Tenancy;

// Keep the bit assignments stable: these values are persisted in Company.ModuleMask.
internal static class TenantModulePolicy
{
    private static readonly string[] Keys =
    [
        "accessControl", "advertising", "commercial", "learning", "library",
        "media", "notifications", "portal", "streaming", "tenantProfile"
    ];
    internal const int All = 1023;
    internal const int Library = 16;
    internal const int Portal = 128;

    internal static bool TryMask(string[]? keys, out int mask)
    {
        mask = 0;
        if (keys is null || keys.Length > Keys.Length) return false;
        foreach (var key in keys)
        {
            var index = Array.IndexOf(Keys, key);
            if (index < 0 || (mask & (1 << index)) != 0) return false;
            mask |= 1 << index;
        }
        // Learning and media depend on Library. Reject inconsistent selections.
        return (mask & ((1 << 3) | (1 << 5))) == 0 || (mask & Library) != 0;
    }

    internal static bool IsEnabled(int? mask, string key)
    {
        var index = Array.IndexOf(Keys, key);
        return index >= 0 && ((mask ?? All) & (1 << index)) != 0;
    }

    internal static string[] Selected(int? mask) => Keys.Where(key => IsEnabled(mask, key)).ToArray();

    internal static Dictionary<string, bool> Flags(int? mask) =>
        Keys.ToDictionary(key => key, key => IsEnabled(mask, key), StringComparer.Ordinal);

    // Route template, not user-controlled path text. Unknown tenant functionality is denied
    // until explicitly classified; core tenant management remains accessible.
    internal static string? RequiredModule(string? template)
    {
        const string prefix = "api/v1/tenants/{tenant:guid}/";
        template = template?.TrimStart('/');
        if (template is null || !template.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var path = template[prefix.Length..].Trim('/');
        var root = path.Split('/', 2)[0];
        return root switch
        {
            "bootstrap" or "activation" or "members" or "module-access" => null,
            "centers" => path.Contains("/catalog", StringComparison.Ordinal) ? "library" : null,
            "access" => "accessControl",
            "advertising" => "advertising",
            "commercial" => "commercial",
            "learning" => "learning",
            "library" or "playback" or "playback-watermark" or "drm" => "library",
            "notifications" => "notifications",
            "portal" => "portal",
            "streaming" or "broadcast" => "streaming",
            "profile" or "localization" => "tenantProfile",
            _ when root.StartsWith("media-", StringComparison.Ordinal) || root.StartsWith("hls-", StringComparison.Ordinal) => "media",
            _ => "unclassified"
        };
    }
}
