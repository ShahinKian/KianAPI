# Central JWT authority (RS256)

Authorization is the only token issuer. InternetRadio validates signatures using public JWKS, issuer, audience, lifetime and the access-token claim, and still checks the live session with Authorization. The gateway forwards tokens; it does not sign them. The DRM service credential and media/portal session secrets are separate and unchanged.

This is a JWT authority with a minimal RFC 8414-style metadata endpoint for the existing custom login API, not a complete OpenID Connect provider or OAuth grant implementation.

## Breaking upgrade

Deploy Authorization and InternetRadio together. HS256 tokens (including old refresh tokens) are deliberately rejected: all users must sign in again. Remove BearerTokens__Key and KIAN_JWT_KEY from every deployment. Do not reuse old shared secrets. Preserve the identity DB and all existing session/tenant checks.

## Windows development

Use PowerShell 7 (pwsh), from the repository root. Create the key once, outside the repository and published web directories. Restrict ACLs to the account running Authorization; back up the key securely. Do not regenerate it on every run.

```powershell
$keyDir = Join-Path $env:LOCALAPPDATA 'KianAPI\jwt'
New-Item -ItemType Directory -Force "$keyDir\previous" | Out-Null
$keyPath = Join-Path $keyDir 'signing.pem'
if (!(Test-Path $keyPath)) {
    $rsa = [System.Security.Cryptography.RSA]::Create(3072)
    try { [IO.File]::WriteAllText($keyPath, $rsa.ExportPkcs8PrivateKeyPem()) }
    finally { $rsa.Dispose() }
}
$env:BearerTokens__SigningPrivateKeyPath = $keyPath
$env:BearerTokens__PreviousPublicKeyDirectory = "$keyDir\previous"
dotnet run --project Kian.Microservices/Kian.Authorization/src/Kian.Authorization.Api --launch-profile http
```

In a **separate** PowerShell window (no private key variables):
```powershell
dotnet run --project Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Api --launch-profile http
```
Development defaults use http://localhost:5001 and audience vodcenter-api. Existing SQL and optional module settings remain necessary. Production requires explicitly configured HTTPS authority (loopback HTTP is allowed for same-host private communication).

## Discovery and deployment

- GET /.well-known/oauth-authorization-server: issuer and jwks_uri
- GET /.well-known/jwks.json: only RSA public n/e, kid, use, alg and kty
- Authorization: BearerTokens__Issuer (canonical origin, no trailing slash), BearerTokens__Audience, BearerTokens__SigningPrivateKeyPath, optional BearerTokens__PreviousPublicKeyDirectory.
- InternetRadio: Authorization__Authority (same issuer), Authorization__Audience (same audience), Authorization__InternalBaseUrl (absolute HTTPS or loopback HTTP, root path with slash). No private key or HMAC JWT secret.
- Plesk: two applications, HTTPS and persistent protected private file outside both web roots; grant read access only to Authorization's app identity. Use a reachable authority URL for discovery. Do not expose private key files through IIS. Upload the publish outputs separately. Verify host supports ASP.NET Core 10 hosting.
- Docker staging: provision signing.pem and previous/ under KIAN_JWT_KEY_DIRECTORY (e.g. /etc/kian/jwt). Mount read-only in Authorization only. Ensure container app UID can read the files and traverse directories; other service accounts must not have access. The staging issuer is loopback within the shared network namespace.
- Backup private key separately and encrypted; do not include in source, images, public artifacts or portal secrets.

## Rotation (operator-controlled, restart required)

1. Generate a new RSA key (2048 bits minimum, 3072 recommended) securely. Publish its public PEM in previous/ while the old key still signs. Restart Authorization, verify both public kids in JWKS, and allow validators to refresh their cached discovery (or restart resource servers).
2. Export the old active public key into previous/, atomically replace signing.pem with the new private key, and restart Authorization. The active kid is the SHA-256 of its public SPKI; signing always uses the active key, verification supports both published keys.
3. Keep the old public key until the longest outstanding refresh lifetime has passed (plus clock/cache margin), then remove it, restart Authorization and refresh resource caches. For compromise, rotate immediately and revoke sessions; do not retain the compromised key.

CI identity/gateway smoke checks public-only discovery, RS256 access/refresh, algorithm confusion, tampered signatures, refresh-token rejection, real login, tenant access, refresh revocation and logout.

The separate JWT rotation fixture checks old-key overlap, new-key signing, expired-key removal and rejection of private PEMs in the public directory.

## First local login and HTTP status

Authorization seeds the initial admin only if the user table is empty (including soft-deleted users) and both BootstrapAdmin:Password (at least 8 characters (use a longer unique password for production)) and BootstrapAdmin:PhoneNumber (Iranian mobile: exactly 11 ASCII digits, starting with 09) are provided. It never resets existing accounts. Use a private development configuration or process-scoped environment variables, remove the bootstrap settings after the initial seed, and never commit credentials. The username is admin.

A POST to /gateway/Auth/login must return 401 for invalid credentials, including unknown, inactive or deleted users. A genuine unmapped route remains 404. The identity smoke checks both a wrong password and an unknown username before successful login.

### Bootstrap startup diagnostics

The blank BootstrapAdmin section in appsettings is intentional. Configure credentials through private process environment variables (BootstrapAdmin__Password and BootstrapAdmin__PhoneNumber). Both absent: startup warns when the users table is empty and does not seed a password. One missing, invalid or too short: startup rejects the incomplete configuration for an empty users table. Existing users (even soft-deleted) prevent bootstrap; startup reports whether an active admin exists and never changes existing credentials or escalates privileges. Missing default roles are created independently. New user and Admin membership commit in one retry-safe transaction.

Windows PowerShell: set the two environment variables in the exact window that runs Authorization, not in the frontend or InternetRadio. Remove the bootstrap variables after initialization; return to a private account recovery procedure if an existing users table has no active admin.

Bootstrap accepts 8–1024 password characters and an Iranian mobile number in 09xxxxxxxxx format. The staging preflight enforces the same input format. A longer unique password is strongly recommended for internet-facing administrators.
