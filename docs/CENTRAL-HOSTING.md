# Central backend, shared data, external frontends

Both hosting scenarios use the same central API, identity service and shared media database. Only the frontend is deployed on a customer host or on the platform host. Do not distribute DB credentials, JWT signing keys or storage credentials to a frontend. No dedicated customer backend or database mode is required.

Configure the central gateway and radio service with exact allowed HTTPS origins through Cors__AllowedOrigins__0, Cors__AllowedOrigins__1 etc. CORS is not authorization: every tenant route still verifies membership by authenticated immutable UserId. A registered user can belong to multiple tenants. Platform Admin provisions tenants and assigns Owner/Editor/Viewer roles. Editor currently has read-only rights pending scoped content writes.

Configure Storage__PrivateRoot to a private mounted SMB/NFS volume on the separate media server, outside the webroot. The current implementation supports mounted filesystem storage, not S3 or direct uploads. Static file serving is disabled in InternetRadio. Existing /Uploads URLs are logical keys and cannot be played until protected delivery is implemented; do not make the private mount public. Production requires signed delivery URLs, HLS, media metadata, content validation, quotas and load tests.

Configure Downstream__AuthorizationHost/Port and Downstream__RadioHost/Port on gateway. Configure matching BearerTokens issuer, audience and secret on central backend services only. Use HTTPS at the public reverse proxy. Restrict SQL and media storage to private network access. The membership migration must be reviewed and applied to the central media database. Legacy usernames must be verified and reassigned; do not automatically trust them. Separate identity and media DbContexts currently exist; all customers share each respective central store. No production database has been migrated.

Build, integration and load tests are pending. Do not merge or deploy before validation. 
