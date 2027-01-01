using System.Security.Cryptography;
using Kian.Core.Domain.Dtos;
using Microsoft.IdentityModel.Tokens;

namespace Kian.Authorization.Business.Services;

// Loaded once per process. Only Authorization receives the private PEM.
public sealed class JwtSigningKeys
{
    public SigningCredentials Credentials { get; }
    public IReadOnlyList<SecurityKey> ValidationKeys { get; }
    public IReadOnlyList<PublicJwk> PublicKeys { get; }

    private JwtSigningKeys(SigningCredentials credentials, List<SecurityKey> validationKeys, List<PublicJwk> publicKeys)
    {
        Credentials = credentials;
        ValidationKeys = validationKeys.AsReadOnly();
        PublicKeys = publicKeys.AsReadOnly();
    }

    public static JwtSigningKeys Load(BearerTokensOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.SigningPrivateKeyPath))
            throw new InvalidOperationException("Configure BearerTokens:SigningPrivateKeyPath with a persistent RSA private PEM.");
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(options.SigningPrivateKeyPath));
        EnsureKeySize(rsa);
        var active = new RsaSecurityKey(rsa.ExportParameters(true)) { KeyId = KeyId(rsa) };
        var keys = new List<SecurityKey>();
        var publicKeys = new List<PublicJwk>();
        AddPublicKey(rsa, keys, publicKeys);
        if (!string.IsNullOrWhiteSpace(options.PreviousPublicKeyDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(options.PreviousPublicKeyDirectory, "*.pem"))
            {
                var pem = File.ReadAllText(path);
                if (pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
                    throw new InvalidOperationException("Previous JWT keys must be public PEM files only.");
                using var previous = RSA.Create();
                previous.ImportFromPem(pem);
                EnsureKeySize(previous);
                AddPublicKey(previous, keys, publicKeys);
            }
        }
        return new JwtSigningKeys(new SigningCredentials(active, SecurityAlgorithms.RsaSha256), keys, publicKeys);
    }

    private static void EnsureKeySize(RSA rsa)
    {
        if (rsa.KeySize < 2048)
            throw new InvalidOperationException("JWT RSA keys must be at least 2048 bits.");
    }

    private static string KeyId(RSA rsa) =>
        Base64UrlEncoder.Encode(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));

    private static void AddPublicKey(RSA rsa, List<SecurityKey> keys, List<PublicJwk> publicKeys)
    {
        var kid = KeyId(rsa);
        if (keys.Any(key => string.Equals(key.KeyId, kid, StringComparison.Ordinal)))
            return;
        var parameters = rsa.ExportParameters(false);
        keys.Add(new RsaSecurityKey(parameters) { KeyId = kid });
        publicKeys.Add(new PublicJwk("RSA", "sig", SecurityAlgorithms.RsaSha256, kid,
            Base64UrlEncoder.Encode(parameters.Modulus!), Base64UrlEncoder.Encode(parameters.Exponent!)));
    }

    // Explicit public-only shape. Never serialize the signing key or RSA private parameters.
    public sealed record PublicJwk(string Kty, string Use, string Alg, string Kid, string N, string E);
}
