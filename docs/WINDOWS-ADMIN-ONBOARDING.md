# Windows local administrator onboarding

This is a development setup, not a production/Plesk deployment recipe.
Keep Authorization, InternetRadio and the API gateway running as separate processes.
The signing private key stays with Authorization; Radio validates central tokens.
The frontend uses the gateway only.

## First customer
1. Sign in with an active platform Admin account and open /management.
2. Enter name and description; leave the owner ID blank to appoint the current authenticated administrator. Alternatively supply a verified active central identity ID.
3. Open the new active customer's workspace from its row. Under the tenant module, create a media center (VOD=10, AOD=20).
4. Inspect the workspace: /api/v1/tenants/{tenant}/bootstrap supplies deployment hints; unconfigured tools are shown separately. Do not override flags in the frontend.

## Platform module databases
The RadioDbContext startup migration manages only DefaultConnection. Each optional platform context requires a separate schema, shared by all tenants of that context; not a separate DB per customer. Do not point all ten contexts at an existing Authorization/Radio database. Do not delete existing tables or mark migrations applied to bypass an error.

| ConnectionStrings key | SQL scripts folder | Suggested NEW local database |
|---|---|---|
| AccessControl | database/access-control | KianStagingAccessControl |
| Advertising | database/advertising | KianStagingAdvertising |
| Commercial | database/commercial | KianStagingCommercial |
| Learning | database/learning | KianStagingLearning |
| Library | database/library | KianStagingLibrary |
| Media | database/media | KianStagingMedia |
| Notifications | database/notifications | KianStagingNotifications |
| Portal | database/portal | KianStagingPortal |
| Streaming | database/streaming | KianStagingStreaming |
| TenantProfile | database/tenant-profile | KianStagingTenantProfile |

Create the intended empty databases explicitly in SSMS using a development deployment login. Use the existing migration inventory and reviewed staging runner with dedicated KianStaging-prefixed databases; the runner rejects an unjournaled nonempty database, mismatched context, changed hash and incomplete prior migration. Python and sqlcmd must be installed, and SQL Server TLS must be trusted. The runner uses SQL authentication and expects SQLCMDPASSWORD in the process environment; supply it securely, never commit it. From repo root:

    python deploy/staging/migrate.py
    python deploy/staging/apply-migrations.py --context Library --database KianStagingLibrary --server YOUR_SQL_SERVER --user YOUR_DEPLOYMENT_LOGIN
    python deploy/staging/apply-migrations.py --context Library --database KianStagingLibrary --server YOUR_SQL_SERVER --user YOUR_DEPLOYMENT_LOGIN --apply --confirm-database KianStagingLibrary

Repeat for each context/database. Do not apply to an existing application database or retry an interrupted migration without inspecting the journal. In Windows authentication-only development, a DBA can alternatively apply the numbered SQL files in order in SSMS on new databases, tracking each applied file; do not mix that process with the staging journal runner.

Only after successful migrations configure the matching ConnectionStrings__ context values in the Radio API process environment or development user secrets. For example, a Windows-authenticated local runtime account with appropriate permissions:

    $env:ConnectionStrings__Library = "Server=localhost;Database=KianStagingLibrary;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"

TrustServerCertificate=True is only for local development if the SQL certificate is self-signed; use certificate validation in production. Use an appropriately restricted runtime identity, not the deployment login. Keep the existing DefaultConnection unchanged.
Restart Radio after configuration changes. Library is also required for Learning. Media requires Library, Media and a configured private S3-compatible store (Storage__S3__Endpoint, Storage__S3__AccessKey, Storage__S3__SecretKey, Storage__S3__Bucket). Configure a private bucket and scoped credentials. Actual media processing requires the corresponding workers, FFmpeg, and broker where enabled; a true module hint does not prove runtime readiness.

## Verify
- Authorization login works through Gateway.
- List and create customer, then select workspace.
- Create VOD/AOD center and verify list.
- Check module visibility against bootstrap, then verify each CRUD flow using real data.
- Test playback/processing, live streaming, learning, ads, billing and notifications with appropriate infrastructure and role checks. Do not treat a visible tile as proof of a production-ready module.
- Keep private keys, credentials and production configuration out of the repository.
