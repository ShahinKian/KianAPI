# Backend v0.9 development handoff (candidate)

## Repeatable disposable integration environment
Prerequisites: Linux or WSL2, Docker, .NET SDK matching global.json, Python 3, OpenSSL, Node.js and access to NuGet/npm. From repository root:
```bash
dotnet restore KianAPI.sln -p:Configuration=Release
dotnet build KianAPI.sln --no-restore -c Release
dotnet test KianAPI.sln --no-build --no-restore -c Release
python3 tests/DrmSqlIntegration/check-migrations.py
dotnet build tests/GlobalizationEfIntegration/GlobalizationEfIntegration.csproj -c Release
bash tests/DrmSqlIntegration/run.sh
```
The SQL runner creates its own disposable container, loopback random port, generated password and synthetic fixture data, then removes the container. Never point fixtures at production. HTTP fixture generates two tenants, three actors, a center, licensed media, courses, subscriptions, notifications and other test data. Fixture JWTs use a random key and are not real login credentials. Fixture host exits after tests; it is not a persistent frontend development server.

## Central application configuration
Use separate empty databases per bounded context, shared by all tenants. Apply each directory's numbered scripts in ascending order exactly once, with a deployment identity, before enabling that module. These are one-time SQL scripts, not idempotent migrations. Runtime identities should have only required DML permissions. Do not copy fixture credentials or data to production.
| Directory | Radio connection string key | Baseline last migration |
|---|---|---|
| access-control | AccessControl | 001 |
| advertising | Advertising | 002 |
| commercial | Commercial | 007 |
| learning | Learning | 020 |
| library | Library | 036 |
| media | Media | 042 |
| notifications | Notifications | 001 |
| portal | Portal | 001 |
| streaming | Streaming | 017 |
| tenant-profile | TenantProfile | 004 |
Use environment variables ConnectionStrings__<key>. Legacy identity and radio schema initialization is separate; existing databases require reviewed backfill, not EnsureCreated against live data. The old central-hosting and platform-databases docs are historical checkpoints; newer module runbooks supersede them.
Gateway routes /gateway/tenants/... to radio and /gateway/Auth/... to identity. Configure Downstream__AuthorizationHost/Port and Downstream__RadioHost/Port, exact Cors__AllowedOrigins__N, matching JWT settings privately, HTTPS reverse proxy. See docs/FRONTEND-API-CONTRACT.md. Never expose database, storage or internal callback credentials. No actual provider checkout, autonomous playout or AI required to scaffold frontend.
## Acceptance checklist
CI build/test, SDK compile and mocked transport, migration sequence, full SQL fixtures, media and classroom configuration gates must pass. Existing HTTP suite tests synthetic authenticated tenant isolation, catalog, playback, course enrollment/assessment, billing, portal and inbox. Real identity login/refresh/revoke through actual gateway, persistent development seed and end-to-end startup remain H2 tasks. No production or comprehensive security certification. Review latest CI rather than historical checkpoint claims. Do not tag release until acceptance review.
