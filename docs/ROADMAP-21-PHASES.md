# KianAPI roadmap (21 phases)
1. Security & Identity
2. RBAC
3. Multi-Tenancy
4. Media CMS
5. Media Storage & Processing (DRM production work deferred)
6. Globalization & Localization (development checkpoint complete; production gates deferred)
7. AOD/VOD (development checkpoint complete; production gates deferred)
8. Live Streaming (current)
9. Education & LMS
10. Virtual Classroom & Assessment
11. Broadcast / Playout
12. Advertising
13. Billing & Commerce
14. Audience
15. White Label
16. OpenSearch
17. ClickHouse Analytics
18. Notification / Webhook
19. Monitoring / DevOps
20. Integration & Load Testing
21. AI Gateway / BYOK (last)

Education supports live, recorded/asynchronous, in-person and hybrid delivery. Separate logical education and assessment domains share tenant identity, authorization, media, content, payments, notification and analytics. Plan courses, modules, lessons, cohorts, instructors, enrollments, schedules, attendance, accessible media and documents, assignments, question banks, assessment attempts, grades, certificates, course commerce and institutional access. Virtual classroom needs realtime WebRTC/SFU, TURN, moderated chat, screen sharing and recording, not just HLS. Offline downloads require explicit rights and secure expiry/sync; recorded asynchronous lessons do not imply download rights. Tenant module entitlements must be enforced server-side and default deny. Education progress is distinct from media telemetry: verified attendance, assessment results and lesson completion policies must not trust raw playback positions. Keep cross-domain references tenant-scoped; no direct cross-database foreign keys. AI remains last. These are planned capabilities, not implemented education APIs. Before production complete deferred DRM tests/provider validation and security review.

## Phase 6 checkpoint
See [Globalization completion and release gates](GLOBALIZATION-CLOSURE.md). CI #197 validated selected real EF and authenticated HTTP fixtures. This is a development milestone, not a production sign-off. Phase 7 resumes with playback lifecycle, catalog and protection parity; deferred external integrations remain mandatory before the relevant production features are enabled.

## Phase 7 checkpoint
CI #214 succeeded at d29622f. See [AOD/VOD security closure](AOD-VOD-SECURITY-CLOSURE.md). Production certification, real provider/CDN/load tests, consumer payment and analytics export remain release gates. Phase 8 begins with channel configuration and schema security, then ingest credentials, worker lifecycle, audience delivery, recording/catchup, health/failover and ad integration.
