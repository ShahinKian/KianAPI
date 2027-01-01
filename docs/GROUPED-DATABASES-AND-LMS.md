# Grouped databases and LMS extraction

Status: **phase 7 — standalone LMS academic, interactive classroom, licensed progress and order operations and opt-in grouped runtime**. Legacy mode remains the default.
All ten module contexts and the media/live worker registrations now support grouped schemas.
The gateway has an opt-in LMS route manifest; existing migration SQL and deployed legacy configuration are unchanged.
Do not migrate or redirect a production database in this phase. The standalone LMS host is opt-in and the combined host still serves the full existing contract.

## Target ownership

| Physical database (logical name) | Owner / module schemas |
| --- | --- |
| Identity | Existing Authorization service (independent, unchanged) |
| Platform | Existing radio core (dbo), access_control, notifications, portal, tenant_profile |
| Commerce | advertising, commercial |
| Media | library, media, streaming |
| Learning | learning (future independent LMS service) |

The four grouped module databases are provisioned by the native .NET migrator.
Identity and radio-core migrations are not part of this tool. A tenant is a row
scope, not a separate database. Existing tenant IDs, public IDs and tenant-scoped
constraints must remain intact.

## Phase 1: staging only

From the repository root, .NET 10 (Windows/Linux/Docker):

```sh
dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --grouped --prefix KianStagingGroupedLocal
dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --self-test
```

The first command only prints a plan. Supply a secure
`KIAN_MIGRATOR_CONNECTION` environment variable and explicit approval to apply
to an isolated SQL instance:

```sh
dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --grouped --prefix KianStagingGroupedLocal --apply --confirm-prefix KianStagingGroupedLocal
```

Remote SQL requires `--allow-remote`; use certificate verification by default.
For a disposable local test SQL instance with a self-signed certificate only,
`--trust-server-certificate` is available. Never commit credentials.

A separate prefix prevents collisions with existing per-module databases.
The grouped mapping is fixed, embeds the original migration resources,
rewrites their reviewed dbo-qualified references to their owning schema, and
hashes the compiled SQL. Each schema retains an independent, fail-closed
journal; the physical database must have an explicit version-1 ownership marker.
The original migration files and their legacy byte hashes do not change.
The staging fixture verifies actual SQL execution, replay, journal counts,
schema ownership and refusal of modified or unmanaged journals/databases.

## Phase 2: run against fresh grouped staging databases

On Windows, the existing local helper now supports an explicit `-Grouped` switch:

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy\local\Start-RadioModules.ps1 -Grouped
powershell -ExecutionPolicy Bypass -File .\deploy\local\Start-RadioModules.ps1 -Grouped -Apply -Run
```

For an isolated local SQL Server with a self-signed certificate, add
`-TrustServerCertificate` only when necessary. Existing identity/JWT and storage
configuration is still required. The grouped launcher targets fresh Platform dbo
and module schemas; it does not preserve/copy existing tenant rows.

For Linux or a Docker test container set `DatabaseLayout__Mode=Grouped` and
`DatabaseLayout__Prefix=KianStagingGroupedLocal` in the process environment.
Set existing `ConnectionStrings__` keys to these catalogs, with the appropriate
credentials and SQL Server addresses:

| Connection key | Catalog suffix (append to prefix) |
| --- | --- |
| DefaultConnection, AccessControl, Notifications, Portal, TenantProfile | Platform |
| Advertising, Commercial | Commerce |
| Library, Media, Streaming | Media |
| Learning | Learning |

Radio checks all configured grouped journals before registering services; grouped
mode requires all eleven keys and matching per-group SQL Server addresses. Workers
check only their applicable connections. SQL credentials need read permissions on
`dbo.KianGroupedLayout` and each relevant schema journal as well as the necessary
module permissions. The native migrator still verifies script digests; runtime
checks the layout marker, context, completed journal versions and expected count.
Update the expected migration counts in `ModuleDatabaseLayout` when new migration
files are introduced; the disposable SQL integration fixture enforces this.

The test fixture builds all ten EF models, executes a query against each schema,
checks legacy model-cache isolation, and runs base Radio EF migrations into Platform dbo.
The existing Docker production deployment configuration is not switched automatically.

## Phases 3–7: standalone LMS service

Four independent projects now live under `Kian.Microservices/Kian.Learning/src`:
Domain (all Learning/Classroom model types), DataAccess (LearningDbContext
and grouped database validation), Business (shared core course operations and
access contract), and Api (independently runnable ASP.NET Core host). Existing
model namespaces are temporarily preserved to avoid breaking existing Radio
consumers. The models and DbContext have been moved, not duplicated.

The standalone API has no Radio, Media, Commerce, or Authorization database
connection or project reference to InternetRadio. It validates JWTs against the
same central Authorization service and forwards the original bearer token and
User-Agent to the authenticated platform access endpoints. Tenant module policy,
membership, owner and content type checks remain under Platform/Media ownership,
with localization preserved through the access decision. Dependency failure
returns 503; missing access remains denied. The shared course operations are
used by both hosts during transition. The shared route inventory now includes 61 routes: 42 academic, six course-commerce, seven classroom scheduling/attendance, one licensed progress-write and five interactive classroom routes.

Current standalone coverage (same existing route prefix):
- Create/list/read courses
- Course translation
- Create course module and lesson (tenant-scoped media validation)
- Change course status with existing optimistic concurrency and validation
- Enrollment creation/revocation and self-reported progress reads and writes (same monotonic, unverified progress semantics)
- Instructor assignment, prerequisite management, and module/lesson translations
- Learning paths, delayed release, reviewed completion and student lists
- Assessment creation, question copy, publication, timed attempts, submission and results
- Issue/list/read/revoke certificates and academic/recorded-order analytics
- Course offers, order creation/cancellation/list and manual payment reconciliation (same feature flags and PlatformAdmin policy; no payment provider integration)
- Classroom schedule/list, seat reservation/release, session status and attendance/roster

The platform decision endpoints require both the original authenticated user bearer
and a separate LMS service credential (32 cryptographically random bytes encoded as
64 hex digits). Set the same secret `InternalServices__Learning__Token` in the Radio
and Learning process environments. Never send it to the browser, commit it or log it.
Non-loopback service calls must use HTTPS. Target membership remains tenant-scoped,
with no global-admin shortcut for the target membership check. Existing combined
routes use the local adapter without requiring this service token.

Use only a verified grouped staging Learning database. Set these process
environment variables, supplying real connection/authentication settings securely:

```powershell
$env:Learning__Enabled = 'true'
$env:DatabaseLayout__Mode = 'Grouped'
$env:DatabaseLayout__Prefix = 'KianStagingGroupedLocal'
$env:Learning__PlatformOrigin = 'http://127.0.0.1:5002/'
# Set InternalServices__Learning__Token to the same securely generated value as Radio.
# Set ConnectionStrings__Learning to the existing grouped Learning catalog.
# Set Authorization__Authority, Authorization__Audience, Authorization__InternalBaseUrl.
dotnet run --project Kian.Microservices/Kian.Learning/src/Kian.Learning.Api --launch-profile http
```

Adjust the platform origin to the running Radio API; non-loopback calls require
HTTPS. This host listens at localhost:5009 using the provided launch profile.
For standalone order creation and manual reconciliation, explicitly supply the same `Learning__Commerce__Enabled` and `Learning__Commerce__ManualConfirmationEnabled` flags as the combined deployment. Both remain opt-in. Manual confirmation stays restricted to PlatformAdmin and verifies current target membership.
The Dockerfile is `deploy/Dockerfile.learning` (build from repository root).
Use the opt-in routing only in isolated staging; do not expose either downstream host directly.

The standalone progress write uses a dedicated tenant/center/content-scoped media
decision endpoint. The Platform/Media owner evaluates current publication, rights,
regional policy and audience entitlement with the authenticated actor; the LMS
still evaluates enrollment, course state, release and monotonic progress in its
own transaction. A denied decision returns 404 and dependency failures return 503;
offline lessons do not require the media decision. Self-reported progress is not
verified playback.

Regional progress is opt-in on both hosts: use the same
`RegionalAccess__HlsEnabled`, `RegionalAccess__TrustedEdge__Enabled` and
`Storage__HlsSegmentProxyEnabled` feature flags. The standalone LMS must receive
requests directly from a dedicated, trusted edge that strips and overwrites
`X-Kian-Edge-Country`. Configure `RegionalAccess__TrustedEdge__Peers__0` (and
additional indexed values if needed) to that edge's actual connection IP, not
an end-user or shared proxy address. Do not enable host-level forwarded-header
processing before peer capture. Keep regional access disabled if this topology
cannot be guaranteed. The LMS sends only its resolved country using the dedicated
authenticated service contract; the raw client or edge header is not forwarded.
The media service rejects a supplied country unless its own regional flags are
enabled and the country is valid. Missing or untrusted country cannot authorize
regional content. The service token must remain private and the internal routes
must not be exposed to browsers.

Interactive classroom policy, join token, hand raise and participant list now
run in the LMS using shared rules. Set the same existing Learning:Interactive
configuration on the LMS for actual join-token issuance. Runtime provider operations,
private live-channel linking/admission, signed webhooks, archive, recording/capture,
playback authorization and recovery workers remain in Radio as integration boundaries.
They still use the same grouped Learning database and must not be duplicated.

An opt-in gateway manifest covers exactly the standalone routes. The existing combined
configuration remains the default. In isolated grouped staging, start the combined Radio
and standalone Learning against the SAME verified grouped Learning catalog, then set
`Downstream__LearningEnabled=true`, `Downstream__LearningHost=localhost`,
`Downstream__LearningPort=5009` and `Downstream__LearningScheme=http` on the Gateway.
Non-loopback requires HTTPS. Keep both downstream hosts private. Provider integration
routes continue to use Radio; never publicly route internal decision endpoints.
Do not enable both direct public writer APIs; use the Gateway. Regional requests
require the verified edge topology above; the default gateway does not establish
trusted country provenance. This staged hybrid cutover does not remove Radio's
Learning database credential or prove independent provider operation.

## Required next phases — no production cutover yet

1. Confirm grouped-runtime CI before enabling this layout outside isolated staging.
2. Complete the independent Kian.Learning service beyond the 61 extracted routes. The current
   InternetRadio API maps Learning, ClassroomPresence and ClassroomOperations
   routes when Learning and Library connections exist. Learning and Classroom
   handlers directly use Radio (tenant membership/rights), Library (playback
   and archival), Media (asset/recording lifecycle) and Streaming (live channel).
   Classroom recovery/revocation/retention workers also run in the current host.
   Merely moving the host or sharing all its database credentials is not
   independent service ownership.
3. Replace those cross-module data accesses with authenticated, tenant-scoped
   contracts: platform access decisions, media asset/playback and recording
   lifecycle, live classroom channel operations, and idempotent events for
   asynchronous tasks. Keep existing LMS permission checks and endpoint
   contracts. Move Learning-owned workers once only, and test gateway routing,
   enrollment, assessment, progress, certificates, classroom and media
   playback. No route switch until integration tests pass.
4. For existing deployments, take verified backups and provision new
   destination databases separately. Copy rows in dependency order (preserve
   keys, identity values where necessary, constraints, and tenant associations).
   Compare row counts per tenant, key sets, relationships, and representative
   workflows; stop writers during the final consistent copy. Keep old database
   connections and deployment manifests for rollback. No destructive operation
   is implemented in phase 1. Never simply rename old databases or insert
   migration history to disguise a mismatch.
5. Switch local/Windows, Plesk and Docker configuration only after verification,
   with independently scoped SQL users and credentials. Keep the front-end
   gateway contract stable.

This phase extends the independently runnable LMS host but does not migrate
existing data, change deployed connection strings, switch the gateway, or complete
all LMS workflows.
