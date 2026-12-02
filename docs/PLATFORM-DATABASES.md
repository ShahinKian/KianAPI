# Central multi-database platform — implementation checkpoint

All tenants share each bounded-context database; customer frontends never connect to SQL or private storage directly. Current services continue to own Identity and InternetRadio (catalog + legacy media). The new Advertising and Streaming modules run in the InternetRadio API process with independent DbContexts and SQL connection strings. This is modular separation, not yet independent microservice deployment.

## Setup
Create two EMPTY SQL Server databases, e.g. KianAdvertisingDB and KianStreamingDB. Apply database/advertising/001_initial.sql and database/streaming/001_initial.sql once to their respective databases using a privileged deployment identity. Runtime DB principals should only have the required DML privileges. These scripts are versioned schema baselines, not EF migrations. No script has been executed on production. Configure ConnectionStrings__Advertising and ConnectionStrings__Streaming in the central API environment. Modules are disabled when their connection string is absent. Existing legacy advertising/live tables are unchanged; no dual-write or data migration has been performed.

## Advertising
Routes are under /api/v1/tenants/{tenant}/advertising (gateway /gateway/tenants/...).
- PUT/GET centers/{center}/policy: placement configuration, ownership, shared percentage, interval seconds, caps.
- POST advertisers, campaigns, campaigns/{campaign}/creatives, campaigns/{campaign}/targets: tenant-owner or platform-admin provisioning; approval by platform admin.
- POST categories, centers/{center}/categories, exclusivity: platform admin contextual classification and scoped exclusivity.
- POST contracts and production-orders; GET campaigns/{campaign}/statistics.
- GET centers/{center}/break-plan?contentId=...: proposed single-item break schedule.
- POST centers/{center}/decision: one ad choice per supplied session and break key; POST events/{delivery}: deduplicated untrusted player events.

No ad URL is returned yet: the private media delivery system must issue playback tokens after entitlement checks. Issued decisions conservatively consume campaign reservations; reported events are NOT verified billable impressions. Session IDs are currently supplied by clients and are not authenticated playback sessions. CPM reservation is preliminary; CPC/CPV/CPCV budgets fail closed. Shared allocation is probabilistic, not a guaranteed inventory share. Category mapping uses approved stored context, not medical audience data. The category tree overlap checker handles exact/wildcard scopes only; ancestor/descendant conflicts still require enhancement. Live decisions are blocked until a trusted cue/session integration exists. Ad contracts and production orders are draft records only; no settlement engine, fraud scoring, agency portal, guaranteed allocation, revenue ledger or invoicing is implemented. No full update/delete management APIs yet.

## Streaming
Routes under /api/v1/tenants/{tenant}/streaming: channels, sources, outputs, schedule, breaks, health. Model supports RTMP/SRT/RTSP/Icecast/HLS inputs, HLS/DASH/WebRTC/Icecast outputs, UTC schedules, time zone, DVR/catch-up flags, recordings, bitrate, resolution, source priority and secret references. These are control-plane records. No actual ingest, transcoding, failover worker, recording worker, DVR, manifest issuance or SSAI is running. Source secrets must be resolved from a private secret store, never from browser-visible configuration.

## Remaining domain separation
Target: Identity, Tenant/Catalog, Advertising, Streaming, Media, Billing, Analytics, Portal/Integration and AI. Keep the existing identity/catalog stores until reviewed migration and data backfill. Cross-database relationships use immutable public IDs and explicit authorization; enforce ownership in services and eventual consistency with outbox/inbox, not cross-database foreign keys. Remaining proposed features from the comprehensive analysis are not implemented by this checkpoint. No build, migration execution, integration, playback or security tests have been run. Do not merge/deploy before verification.
