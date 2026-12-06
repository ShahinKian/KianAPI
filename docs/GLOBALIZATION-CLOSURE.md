# Phase 6 — globalization development checkpoint

Baseline: cc0a0f7a290a484bbc6848c7aa60f349c63959a6; backend validation [197](https://github.com/ShahinKian/KianAPI/actions/runs/47616299250) succeeded. Scope is the feature branch only. This closes the planned foundational development pass, not production certification.

| Workstream | Implemented foundation | Evidence / boundary |
|---|---|---|
| Locale foundation | Culture, fallback, timezone, calendar | Locale fixtures; [foundation](GLOBALIZATION-FOUNDATION.md) |
| Tenant/user preferences | Tenant settings, user locale negotiation | SQL preferences/rowversion; [middleware](GLOBALIZATION-REQUEST-LOCALE.md) |
| Multilingual CMS | Content/category/person translations | SQL tenant FKs and Unicode; [CMS](GLOBALIZATION-CONTENT-CMS.md) |
| Delivery/search | Localized catalog and metadata projections | Real EF search, fallback, region tests; [EF](GLOBALIZATION-EF-INTEGRATION.md) |
| API messages | Opt-in localized problem responses | Selected message codes, not global localization; [messages](GLOBALIZATION-API-MESSAGES.md) |
| Media accessibility | Track inventory, captions, preferences | FFmpeg synthetic media and SQL constraints; [tracks](GLOBALIZATION-TRACK-INVENTORY.md) |
| International commerce | Currency, regional pricing, tax/discount, coupon, market, payment intent | SQL and pure calculation tests; [payments](GLOBALIZATION-PAYMENT-PROVIDERS.md) |
| Regional access | Rights, trusted edge, opt-in HLS and catalog | EF and selected HTTP; [HLS](GLOBALIZATION-REGIONAL-HLS.md) |
| Storage/CDN | Country policy, transfer guards, audit, advisory CDN selection | SQL schema constraints; [storage](GLOBALIZATION-STORAGE-REGION-AUDIT.md), [CDN](GLOBALIZATION-REGIONAL-CDN.md) |
| Integration | SQL Server, EF, JWT HTTP on loopback | [HTTP](GLOBALIZATION-HTTP-INTEGRATION.md); not full production startup |

## Mandatory release gates (open)

- Security/operations: confirm actual connection peer before forwarded headers, trusted edge overwrites country header, block direct origin access, test forged headers with trusted/untrusted peers and actual edge. Validate all protected HLS routes, revocation, session concurrency and load. Keep opt-ins off until verified.
- Media: verify encrypted HLS and watermark end-to-end, external DRM provider certification, actual multi-track transcoding/player behavior, region-aware cover/caption and linear delivery. Existing signed links may outlive revocation.
- Storage: verify actual physical storage and worker regions, local temporary files, backups, databases and all write paths; validate worker routing and failover in real deployment. Country labels are administrative assertions, not legal or geographic attestation. Audit is recorded inventory only.
- CDN: advisory edge codes only; no actual routing, health-based provider failover, token exchange or cache purge. Verify no-store and origin isolation before activation.
- Commerce: external payment provider, signed webhook verification, idempotent settlement, refund and expiry/reconciliation; mandatory tax determination and currency registry verification. No live payment integration.
- Testing: extend authenticated HTTP coverage to real host configuration, central identity, RBAC assignments, concurrency, media and commerce, negative cases; green CI does not prove complete tenant isolation or production security.

## Phase 7 resume order

1. Playback lifecycle and session renewal/revocation parity across HLS, original delivery and DRM; regression tests.
2. Catalog/discovery, playlist/history/continue and structure correctness; paging and query tests.
3. Entitlements and access policies, paid subscription integration without trusting client claims.
4. Playback quality/telemetry, seek/resume semantics and accessibility.
5. AOD/VOD integration review and deployment gates before Live Streaming.

Maintain tenant-scoped authorization, cancellation, bounded queries, transactional changes and explicit feature flags. AI remains phase 21. Do not remove failing tests to advance phases.
