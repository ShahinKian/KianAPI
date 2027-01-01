# Admin completion acceptance sequence

This document distinguishes connected UI from production/runtime readiness.

1. Local module setup and central dashboard: dedicated databases, journaled migrations, actual connection diagnostics, identity account search/create, choose owner and create customer, profile save with optimistic concurrency.
2. Tenant & access: test member grant/revoke/role and center creation; build center edit/activation and search/pickers where backend contract permits; authorization isolation test for every write.
3. Library & media: create category and content, metadata, rights, publish, upload private storage, jobs/retries, playback, DRM. Verify with S3, broker, FFmpeg and synthetic media; do not claim playback based on metadata CRUD.
4. Streaming: configure sources and outputs, schedule, record, runtime health, DVR and failover using real ingest/runtime. Test rejection of cross-tenant sources.
5. Learning: course/lesson/class creation and operations, enrollments, assessments, certificates, orders and attendance. Verify with learner and owner sessions.
6. Advertising: full campaign lifecycle, targeting, creatives, contract/order and reports; actual live cue integration and billable event verification must be tested separately.
7. Commercial: plans, subscriptions, invoices, tax, coupon, markets, currency and price rules; validate actual payment provider before online checkout.
8. Portal & notifications: branding/page/domain lifecycle and delivery; test tenant isolation and published content visibility.
9. Analytics & deployment: verify real operational metrics, audit/retention, backup/restore, security, browser tests, and supported hosting topology. Shared Plesk alone may be insufficient for worker/runtime infrastructure.

No unsupported endpoints or fabricated status flags should be added just to fill a menu. Each package must pass backend validation, frontend validation and appropriate runtime acceptance before being marked complete.
