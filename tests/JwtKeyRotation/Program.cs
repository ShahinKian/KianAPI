using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Kian.Authorization.Business.Services;
using Kian.Core.Domain.Dtos;
using Microsoft.IdentityModel.Tokens;

var work = Directory.CreateTempSubdirectory("kian-jwt-fixture-");
try
{
    var oldFile = Path.Combine(work.FullName, "old.pem");
    var newFile = Path.Combine(work.FullName, "new.pem");
    var publicDir = Directory.CreateDirectory(Path.Combine(work.FullName, "public")).FullName;
    using var oldRsa = RSA.Create(2048);
    using var newRsa = RSA.Create(2048);
    File.WriteAllText(oldFile, oldRsa.ExportPkcs8PrivateKeyPem());
    File.WriteAllText(newFile, newRsa.ExportPkcs8PrivateKeyPem());
    var before = Load(oldFile, publicDir);
    var token = Issue(before);
    File.WriteAllText(Path.Combine(publicDir, "old.pem"), oldRsa.ExportSubjectPublicKeyInfoPem());
    var after = Load(newFile, publicDir);
    if (after.PublicKeys.Count != 2 || before.Credentials.Key.KeyId == after.Credentials.Key.KeyId)
        throw new InvalidOperationException("Rotation failed to publish both distinct kids.");
    Validate(token, after);
    var updated = Issue(after);
    Validate(updated, after);
    Reject(updated, before);
    File.Delete(Path.Combine(publicDir, "old.pem"));
    var retired = Load(newFile, publicDir);
    Reject(token, retired);
    Validate(updated, retired);
    File.WriteAllText(Path.Combine(publicDir, "invalid.pem"), oldRsa.ExportPkcs8PrivateKeyPem());
    try
    {
        Load(newFile, publicDir);
        throw new Exception("Private PEM in public key directory was accepted.");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("public PEM", StringComparison.Ordinal)) { }
    Console.WriteLine("JWT rotation fixtures passed.");
}
finally
{
    work.Delete(recursive: true);
}

static JwtSigningKeys Load(string file, string previous) => JwtSigningKeys.Load(new BearerTokensOptions
{
    Issuer = "https://auth.example.test",
    Audience = "vodcenter-api",
    SigningPrivateKeyPath = file,
    PreviousPublicKeyDirectory = previous
});

static string Issue(JwtSigningKeys keys) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
    "https://auth.example.test", "vodcenter-api", new[] { new Claim("token_use", "access") },
    DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), keys.Credentials));

static void Validate(string token, JwtSigningKeys keys) => new JwtSecurityTokenHandler().ValidateToken(token,
    new TokenValidationParameters
    {
        ValidIssuer = "https://auth.example.test", ValidAudience = "vodcenter-api",
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true,
        ValidateIssuerSigningKey = true, IssuerSigningKeys = keys.ValidationKeys,
        RequireExpirationTime = true, ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
        TryAllIssuerSigningKeys = false, ClockSkew = TimeSpan.Zero
    }, out _);

static void Reject(string token, JwtSigningKeys keys)
{
    try { Validate(token, keys); }
    catch (SecurityTokenException) { return; }
    throw new InvalidOperationException("Unexpected key accepted.");
}
