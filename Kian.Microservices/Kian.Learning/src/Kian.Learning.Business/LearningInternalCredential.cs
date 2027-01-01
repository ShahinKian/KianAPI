#nullable enable
using System.Security.Cryptography;

namespace Kian.Learning.Business;

/// <summary>Dedicated service-to-service credential; the original user bearer is also required.</summary>
public static class LearningInternalCredential
{
    public const string ConfigurationKey = "InternalServices:Learning:Token";
    public const string VerifiedCountryHeader = "X-Kian-Learning-Verified-Country";
    public const string Header = "X-Kian-Learning-Service";

    public static bool IsValid(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    public static bool Matches(string? expected, string? actual)
    {
        if (!IsValid(expected) || !IsValid(actual)) return false;
        var left = Convert.FromHexString(expected!);
        var right = Convert.FromHexString(actual!);
        try { return CryptographicOperations.FixedTimeEquals(left, right); }
        finally
        {
            CryptographicOperations.ZeroMemory(left);
            CryptographicOperations.ZeroMemory(right);
        }
    }
}
