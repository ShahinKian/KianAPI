# Backend v0.9 — Frontend Ready release gates

Target: a stable development baseline, not a production certification. Branch feature/multitenant-aod-vod. AI remains last. Preserve security, tenant isolation, modular data ownership and server-side authorization.

Baseline: CI #303 success at 9311ffdd80581ceb7928c59ddc6474ece6095d5e.

## Release work packages
- A — Classroom and monitoring closure: stable operations contract and disabled-feature visibility; real provider acceptance remains gated. Candidate changes in this commit; CI required.
- B — Assessment foundation: question banks, immutable published assessments, attempts, scoring and reviewer authorization; tenant isolation and integrity tests.
- C — Broadcast and advertising: audit existing endpoints, complete essential scheduling and campaign flows, document unsupported provider-dependent actions.
- D — Commerce: audit essential plan/order/payment and entitlement flows; no simulated payment success; real provider reconciliation remains gated.
- E — White label and tenant settings: branding, locale and tenant routing contracts, secure public discovery.
- F — Notification foundation: tenant-scoped inbox, read state, bounded delivery and authorization.
- G — API contract: enumerate frontend endpoints, OpenAPI/DTO/error/pagination consistency, authentication and role matrix, typed-client generation feasibility.
- H — Integration and handoff: repeatable synthetic seed, end-to-end core scenarios, migration ordering, staging setup, acceptance checklist, release tag only after review.

## Required to start frontend
All eight packages reviewed, required CI green, no known critical/high security blockers in enabled flows, API contracts and permission matrix published, reproducible dev setup and seed, core login/tenant/catalog/content/enrollment workflows tested. Unsupported integrations must be explicitly disabled or exposed as unavailable, never falsely reported successful. Any new major dependency must pass NuGet audit. No arbitrary percentage is a release gate.

## Deferred production gates
Real LiveKit/Egress, MediaMTX, storage and DRM interoperability, payment providers, OTLP collector and alert delivery, load/failover tests, backup/restore drills, production secrets and deployment review. OpenSearch, ClickHouse, advanced analytics and AI are parallel/later work, not frontend start blockers. Reassess scope at package H; do not declare v0.9 released merely because this document exists.

Package B1 candidate: migration 019, course-scoped immutable published single-choice assessments, owner authoring, enrolled learner reads and one server-scored submission. No timer, randomization, retake, shared bank or reviewer workflow yet; B remains open pending dedicated fixtures and further scope. CI pending.

Package B2 candidate: same-course question snapshot reuse, owner paginated result roster, course-state rechecks, owner answer-key holders cannot submit, HTTP fixtures for authoring/publish/key isolation/scoring/replay/roster. No schema change. Timed attempts, retakes and cross-course shared question bank intentionally remain unimplemented; B still open. CI pending.

Package B3 candidate: migration 020 adds optional 1–180 minute assessment duration (0 untimed) and one immutable server start/deadline per enrolled learner. Timed questions hidden before start/after expiry; submission requires an unexpired start. Retry never extends deadline; deadline capped by enrollment. Tests cover copying, timing and expiry. One-attempt policy retained for v0.9, retakes and cross-course reusable bank deferred, no automated completion or proctoring. CI pending. B can close as a bounded v0.9 foundation after green CI.

Package B closed for bounded v0.9 at CI #308. Package C1 candidate: advertising management read contracts (advertisers, global active categories, campaign details without storage keys), tenant-owned campaign deactivation, broadcast excludes classroom-only channels and validates null slots/rowversion. HTTP fixtures cover management access and missing resources. No schema change. Continuous playout, verified impressions, settlement and already issued delivery revocation are not certified. CI pending.

Package C2 candidate: read-only schedule validation report, published non-classroom content required for recorded/fallback broadcast assets, tenant-owned creative deactivation and HTTP fixtures for draft validation/foreign access/creative replay denial. No schema change. Continuous playout and verified ad delivery remain deferred production gates; C can close for bounded v0.9 after green CI. Already signed URLs are not instantly revoked.

Package C closed at CI #310 for bounded v0.9. Package D1 candidate: tenant invoice summary with recorded balance, pending intent and reconciliation indicators; online checkout explicitly unavailable; optional expected base amount/currency checked for all subscription price paths. Existing manual administrator payment semantics and subscription activation unchanged. No migration. HTTP fixtures cover commercial plan access and missing invoice; additional payment lifecycle fixtures pending. CI pending.

Package D2 candidate: explicit admin expiry of expired unassigned staging intents (cancelled with audit actor/time); pending provider-assigned intents never auto-cancelled. Payment write conflicts handled; HTTP fixture replaces direct paid status mutation with staged intent, expiry, partial payment, retry, balance, overpayment denial and full payment. No new migration; actual provider settlement, refunds and accounting integration deferred. D can close for bounded v0.9 after green CI.

Package D closed at CI #312. Package E1 candidate: owner portal settings/pages/domains read contracts, mandatory optimistic concurrency on portal settings update (PUT now returns 200 with rowVersion), administrator domain removal and no-store public resolution. Isolated Portal database and HTTP fixtures added. Domain verification remains an external operator assertion, not automated DNS or TLS; arbitrary JSON theme/layout values must be rendered as data only, never raw HTML/CSS/JS. Module discovery and safe public theme projection remain E2 work. CI pending.

Package E2 candidate: authenticated tenant bootstrap with role hints, deployment module availability, safe branding hex color projection and localization defaults/settings, no-store. Public resolution uses safe theme projection too; public layout remains data-only and requires frontend component schema validation. Module flags are deployment hints, not per-tenant entitlements or permissions; backend authorization remains mandatory. Optional modules are not probed for health. CI pending. E can close for bounded v0.9 after green CI; tenant-specific module licensing and DNS/TLS automation deferred.

Package E closed at CI #314. Package F candidate: optional Notifications database (migration 001), private tenant/member inbox, unread count/filter, idempotent read and admin single-recipient dispatch with explicit membership even for global admins, GUID idempotency, 100/hour per sender/tenant and 10000 rows per recipient/tenant limits. Plain text only; no HTML rendering, broadcast fanout, external delivery, retention worker or automatic domain-event producers yet. Cross-database membership checks are not atomic; recipient access rechecked at read. Bootstrap flag is deployment hint. SQL/HTTP fixtures added. F can close for bounded v0.9 after green CI.

Package F closed at CI #315. G1 candidate: documented frontend gateway/auth/role/error conventions and initial manually typed TypeScript client for bootstrap and inbox. Existing development OpenAPI confirmed; full schema coverage and generated SDK remain pending. No new dependencies in backend. CI pending.

Package G2 candidate: expanded manually typed SDK for initial screen discovery, catalog, courses, live channels, invoices and broadcast validation; mocked transport fixtures run in CI; panel-level access matrix. This is not comprehensive OpenAPI schema coverage or generated SDK. G may close for initial frontend scaffolding after green CI; H must review remaining contract gaps and core end-to-end gates.

Package G closed at CI #317 for initial frontend scaffolding. H1 candidate: migration sequence and runner coverage check, access-control schema added to disposable SQL runner, actual licensed library catalog HTTP fixture, consolidated development handoff. Real identity/gateway and persistent dev seed not yet verified; H remains open. CI pending.

H1 passed CI #318. H2 candidate adds mandatory real-service identity/gateway smoke with fresh SQL, login, tenant provision, bootstrap, refresh rotation and logout. Persistent developer environment remains operator-provisioned; production providers and full security/load acceptance deferred. Do not declare release until CI passes and review remaining startup/migration issues.
