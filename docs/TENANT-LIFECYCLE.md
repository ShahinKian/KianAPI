# Tenant lifecycle checkpoint

All tenants share the central databases. Company.PublicId remains the tenant identity. TenantProfile is a shared optional database, not one database per tenant. Configure ConnectionStrings:TenantProfile and apply database/tenant-profile/001_initial.sql to an empty database. Profile access is owner/admin only. Profile updates require the previous rowVersion (base64); creation omits it.

POST /api/v1/tenants now requires ownerUserId, verified by the central Authorization service before saving Company and initial Owner together. Existing callers must supply that field. Existing ownerless tenants are not automatically repaired. The existing member administration endpoints remain platform-admin only. Membership changes serialize against competing owner changes; this protects the last recorded owner, not against external deactivation of all owners in Identity. Identity and Radio databases do not share a transaction.

GET /api/v1/tenants/administration?active=false allows platform admins to find suspended tenants. PUT /api/v1/tenants/{tenant}/activation with {"active":false} suspends, and true reactivates. No content or financial records are deleted. New tenant-scoped requests are denied by TenantAccess when suspended. Existing signed media URLs remain valid until expiry, and legacy platform-admin APIs and external media workers require separate enforcement. Activation changes are logged, not yet committed to a durable security audit in the same transaction.

The gateway now exposes /gateway/portal/resolve for verified public portal metadata. Frontend origins still require explicit configuration.

Next gates: owner-delegated invitations, atomic onboarding across modules with compensation, plan entitlements and quotas, resource usage, feature flags, active-owner recovery, tenant audit and integration tests. No production SQL applied. AI remains the final phase.
