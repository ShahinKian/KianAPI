# Storage placement and retention checkpoint

Apply 015_quarantine_locations.sql and 016_retention_policy.sql after earlier scripts. Storage:AutomaticPlacement defaults false. Explicit tenant assignments always take priority; automatic mode only considers configured, enabled destinations with a positive declared capacity and ranks by remaining logical bytes. No live disk health or network latency measurement; concurrent admissions rely on serializable SQL transactions. No fallback for an explicit placement that is full or unavailable.

Quarantine journal now identifies the storage location; existing rows default to primary. Hold and absence checks resolve that location. This does not authorize physical deletion and does not prove absence of retained object versions.

Platform-admin retention endpoints under /api/v1/tenants/{tenant}/media-retention expose GET/PUT policy, GET retired-candidates and GET archive-candidates. Defaults are 30 days since variant retirement and 365 days since original creation. The archive candidate endpoint filters a paginated asset scan against archived library content in a separate database; pages may be sparse. Results are advisory, not deletion authorization or evidence of last playback. No storage operation is performed. Migration and integration tests remain required.

Cross-storage transfer, checksum verification, durable copy jobs and source retention, failover/replication, physical archival, automated deletion, DRM and operational testing remain outstanding.
