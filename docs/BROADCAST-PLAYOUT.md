# Broadcast scheduling and playout checkpoint

## Current scope
The Streaming database contains a versioned daily rundown for each tenant/channel. This is the scheduling control plane, not an actual continuous broadcast engine. Existing CompanySchedule and LiveSchedule remain unchanged; no automatic migration or synchronization is implemented. BroadcastPlan is authoritative only for clients of the new broadcast API.

Apply database/streaming/002_broadcast.sql after 001_initial.sql, following backup and test. Library, Media and Advertising connections are required for validating referenced assets and ads. No production database changes have been performed.

## API
Base: /api/v1/tenants/{tenant}/broadcast (gateway equivalent /gateway/tenants/{tenant}/broadcast).
- POST /channels/{channel}/plans: local broadcast date, new revision.
- GET /channels/{channel}/plans?date=YYYY-MM-DD
- GET /plans/{plan}/slots
- PUT /plans/{plan}/slots: replace draft slots with rowVersion (base64) and slots array.
- POST /plans/{plan}/approve and /publish: platform administrator.
- GET /channels/{channel}/epg?date=YYYY-MM-DD: scheduled metadata for members.
- GET /channels/{channel}/rundown: platform administrator; current and upcoming two hours.
- POST /plans/{plan}/events: platform administrator; idempotent externally reported execution events.

All slots are absolute UTC intervals. Broadcast day uses the channel time zone; do not assume every day is 24 hours. Approval requires complete coverage with no gaps or overlaps. Fixed timing only. Recorded items may specify in-point; asset duration is currently taken from catalog metadata, not trusted probe duration. Live and AdBreak require fallback assets, but looping and actual fallback switching are not implemented. Direct ad creative validation currently permits tenant-owned campaigns only; platform inventory, exclusivity and delivery budgets are not yet integrated with this linear scheduling path. Do not treat schedule or operator events as verified billing impressions.

## Next implementation gates
1. Add trusted probe durations, media rights and readiness, source failover rules and resource revalidation at execution.
2. Dedicated playout worker on separate media server; per-channel leader lease and fencing; durable command/event transport; continuous output via FFmpeg/MediaMTX or an evaluated radio automation engine. No shell command interpolation or untrusted source URLs.
3. Explicit hard/soft starts, transitions, overrun/underrun policy, clock markers, time signals, filler pools, emergency override with audit, safe handover of published revisions.
4. Recurring weekly templates, calendar exceptions, copy/repeat, bulk imports, program/episode metadata, rights, reconciliation with legacy schedules.
5. Linear advertising inventory, contractual exclusivity, dynamic break fill, duration matching, fallback, ad delivery verification and settlement.
6. Machine credentials scoped to individual channels, operator roles, execution log integrity, actual now/next, EPG export, recording/catch-up.
7. SQL integration and concurrency tests, time-zone/DST and midnight tests, actual playout continuity, recovery and load tests.

Build success does not establish operational playout readiness. Never enable autonomous broadcast until the worker and fallback paths have been tested.
