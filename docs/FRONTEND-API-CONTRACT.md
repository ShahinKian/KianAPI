# Frontend contract v0.9 — starter
Use HTTPS gateway base /gateway; private direct development base /api/v1. Gateway forwards tenant paths and /portal/resolve; internal callbacks must not be exposed. Auth POST /gateway/Auth/login (username,password), /refreshToken and /logout (refreshToken in JSON body; logout authenticated). Never put tokens in URLs or logs. Use server-side session/BFF with secure cookies and CSRF protection; bearer remains server-side. Do not retry mutations automatically.
## Discovery and access
| Screen | Route relative to /gateway | Access |
|---|---|---|
| Create tenant | POST /tenants/ | PlatformAdmin; omitted or zero ownerUserId uses authenticated admin; explicit positive owner must be active |
| Tenant picker | GET /tenants/ | authenticated; global Admin may see all active tenants |
| Centers | GET /tenants/{tenant}/centers | tenant access |
| Bootstrap | GET /tenants/{tenant}/bootstrap | tenant access; hints only |
| Catalog | GET /tenants/{tenant}/centers/{center}/catalog | center access |
| Portal settings | GET /tenants/{tenant}/portal/ | owner or global Admin |
| Public portal | GET /portal/resolve?host=... | verified domain and published page |
| Invoice summary | GET /tenants/{tenant}/commercial/invoices/{invoice}/summary | owner or global Admin |
| Inbox | GET /tenants/{tenant}/notifications/ | explicit member, recipient only |
| Read | PUT /tenants/{tenant}/notifications/{id}/read | recipient only |
| Dispatch | PUT /tenants/{tenant}/notifications/dispatch/{id} | platform Admin plus explicit membership |
| Broadcast validation | POST /tenants/{tenant}/broadcast/plans/{plan}/validate | broadcast.edit |
| Assessment start | POST /tenants/{tenant}/learning/courses/{course}/assessments/{assessment}/start | enrolled learner, not owner |
Backend checks are authoritative; module flags and role hints are not authorization. Permission catalog is TenantPermissions.cs (content rights/create/edit/metadata/review/publish, media.upload, broadcast.edit/approve/publish); assignments may be center-scoped. Global administrator bypass exists for many management routes, not inbox. 
## Conventions
GUID strings, ISO 8601 UTC timestamps, base64 rowVersion; send latest version for updates. Never convert money to floating-point for financial calculations; preserve decimal precision at integration boundary. Existing responses vary: arrays, items envelopes and 204. Do not assume one global error body. 400 invalid, 401 authentication, 403 forbidden, 404 missing or hidden, 409 conflict, 410 expired, 429 throttled, 503 unavailable. Do not expose raw error payloads to users. No automatic checkout, provider verification or playout claims.
Radio service already registers OpenAPI and maps /openapi/v1.json only in Development. Anonymous result projections may have incomplete schemas; generated SDK is not yet a reliable full contract. Starter SDK in sdk/typescript/client.ts is manually typed for bootstrap/inbox only; no runtime validation. Remaining modules require contract review. Public theme allowlist is safe hex only; page layout must be rendered via fixed components with validated props, never HTML.

## G2: initial screen contracts
SDK adds tenant picker, centers, licensed library catalog, course list/detail, live channels, invoice summary and broadcast validation. Catalog path is /tenants/{tenant}/library/centers/{center}/catalog (array), distinct from legacy /centers/{center}/catalog (envelope). Course list and channels return arrays; course detail returns curriculum with nullable lesson content references. Published listings do not imply playback entitlement. Invoice numeric fields are display-only in JS; do not perform financial arithmetic with them. Broadcast validation is a POST read-only report, not publish or runtime verification.
| Panel | Initial scope | Authority |
|---|---|---|
| Platform admin | tenant administration, members, manual payments | PlatformAdmin policy; active tenant and endpoint checks |
| Tenant admin | centers, portal, course authoring | owner or global Admin |
| Creator studio | content authoring/review, media | explicit TenantPermissions, center scope where applicable |
| Media portal | licensed catalog, channels, own inbox | tenant membership/access plus playback entitlement |
| Learning portal | published courses, enrollment, own assessments | tenant access plus course enrollment for protected actions |
| Live studio | schedule editing/approval/publication | distinct broadcast permissions; owner/admin for channel management |
This matrix is guidance, not a complete per-route permission registry. SDK transport tests use synthetic mocked fetch; no actual gateway test or runtime schema validation. Existing OpenAPI is development-only; comprehensive generated SDK deferred while incremental typed screen contracts are used.
