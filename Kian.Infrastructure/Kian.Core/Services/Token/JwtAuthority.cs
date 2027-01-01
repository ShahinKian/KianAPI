#nullable enable
namespace Kian.Core.Services.Token;

public static class JwtAuthority
{
    // Canonical root origin; HTTP is permitted only on loopback for local development/internal deployment.
    public static Uri RequireOrigin(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) &&
             !(string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || !string.Equals(uri.AbsolutePath, "/", StringComparison.Ordinal) ||
            !string.Equals(value, uri.GetLeftPart(UriPartial.Authority), StringComparison.Ordinal))
            throw new InvalidOperationException("JWT authority must be a canonical HTTPS origin (HTTP loopback allowed), without trailing slash.");
        return uri;
    }
}
