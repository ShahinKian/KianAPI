# Shared database AOD/VOD — initial implementation

One RadioDbContext database, Company as tenant, VodCenter as audio or video catalog. A personal workspace is a Company record with one member. Global Admin provisions companies using existing endpoints and assigns access using immutable numeric identity IDs. Existing username-based CompanyUser rows are NOT automatically trusted or migrated; verify and grant memberships explicitly. The temporary uid: prefix avoids a schema change; replace with a dedicated indexed UserId and unique (CompanyId, UserId) in a reviewed migration. Verify target identity IDs before granting access.

Configure InternetRadio BearerTokens__Key, BearerTokens__Issuer, BearerTokens__Audience identically to Authorization through secrets/environment. Do not expose service ports publicly. Existing JWTs must be discarded and users must log in again (token_use claim). Legacy InternetRadio APIs are restricted to global Admin. Tenant API provides membership-scoped read catalog; write operations remain global Admin pending per-tenant roles. Access tokens are validated locally; immediate central session revocation is not yet implemented. Existing wwwroot files are still public and must not contain confidential media; private delivery and signed URLs are a production blocker.

API:
- GET /api/v1/tenants/
- POST or DELETE /api/v1/tenants/{tenantGuid}/members/{identityUserId} (Admin)
- GET or POST /api/v1/tenants/{tenantGuid}/centers (POST Admin)
- GET /api/v1/tenants/{tenantGuid}/centers/{centerGuid}/catalog
- page=1&size=25, max size 100

Test before deployment: 401 no token / refresh token; 403 member on legacy/admin operations; 404 unrelated tenant or center; valid member sees own catalog; revoked membership loses access; inactive company/center excluded; pagination bounded. Build and SQL integration tests pending. No claim of production readiness. Add gateway routes, tenant write RBAC, private media storage/HLS, rate limiting, integration tests, migration indexes and load tests before launch.
