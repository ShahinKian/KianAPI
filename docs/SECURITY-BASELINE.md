# Security baseline

- Authorization requires explicit Cors:AllowedOrigins. Radio service requires Authorization:InternalBaseUrl (HTTPS, or loopback HTTP for single-host development). Use an internal TLS endpoint and do not route /internal/session/validate through the public gateway.
- Radio JWT validation now calls Authorization on every authenticated request, forwarding the token and User-Agent. Non-success and network errors fail closed. No caching of positive revocation decisions. This is intentionally a correctness baseline; measure latency/load before introducing bounded caching or a distributed session registry.
- BootstrapAdmin:Password (minimum 16 characters) and BootstrapAdmin:PhoneNumber must be supplied through deployment secrets to initialize a new empty user database. Remove bootstrap secrets after provisioning. Existing default admin credentials must be rotated independently. Existing users are not changed.
- Logout refresh token revocation is constrained to the authenticated user. Refresh rotation concurrency, current access token revocation without a valid refresh token, live role revalidation, membership provisioning and full RBAC remain separate work.
- No SQL changes. Do not expose internal routes directly to public ingress. No AI implementation in this phase; AI BYOK is the final phase.
