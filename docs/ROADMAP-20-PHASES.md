# Superseded by ROADMAP-21-PHASES.md

# KianAPI roadmap (20 phases)
1. Security & Identity
2. RBAC
3. Multi-Tenancy
4. Media CMS
5. Media Storage & Processing (DRM production work deferred)
6. AOD/VOD (current)
7. Live Streaming
8. Education & LMS
9. Virtual Classroom & Assessment
10. Broadcast / Playout
11. Advertising
12. Billing & Commerce
13. Audience
14. White Label
15. OpenSearch
16. ClickHouse Analytics
17. Notification / Webhook
18. Monitoring / DevOps
19. Integration & Load Testing
20. AI Gateway / BYOK (last)

Education supports live, recorded/asynchronous, in-person and hybrid delivery. Separate logical education and assessment domains share tenant identity, authorization, media, content, payments, notification and analytics. Plan courses, modules, lessons, cohorts, instructors, enrollments, schedules, attendance, accessible media and documents, assignments, question banks, assessment attempts, grades, certificates, course commerce and institutional access. Virtual classroom needs realtime WebRTC/SFU, TURN, moderated chat, screen sharing and recording, not just HLS. Offline downloads require explicit rights and secure expiry/sync; recorded asynchronous lessons do not imply download rights. Tenant module entitlements must be enforced server-side and default deny. Education progress is distinct from media telemetry: verified attendance, assessment results and lesson completion policies must not trust raw playback positions. Keep cross-domain references tenant-scoped; no direct cross-database foreign keys. AI remains last. These are planned capabilities, not implemented education APIs. Before production complete deferred DRM tests/provider validation and security review.
