# Grouped databases and LMS extraction

Status: **phase 1 — isolated staging provisioning only**. The deployed API, EF
model mappings, gateway, existing migration SQL, and legacy launcher are unchanged.
Do not point any running API or media worker at these schemas yet.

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

## Required next phases — no production cutover yet

1. Add explicit runtime grouped-layout configuration, EF schema mapping and
   model-cache isolation. Verify all ten contexts and standalone media/live
   worker registrations. Verify base Radio EF migrations in Platform dbo;
   keep authorization independent. Fail startup when layout/database mismatch.
2. Introduce an independent Kian.Learning service. The current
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

This phase does not migrate existing data, change runtime connection strings,
or deploy a standalone LMS service.
