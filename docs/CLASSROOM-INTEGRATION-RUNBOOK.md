# Classroom integration deployment and acceptance (10-B4a)

This is an isolated pilot, not production certification. The base Compose remains usable without the overlay. Use Linux Docker with an operator-approved, pinned image digest for each component. Never use real learner recordings in this environment.

## Setup
1. Apply all numbered Learning, Library, Media, Streaming and dependent module migrations in order; back up databases first. Upgrade all API replicas before enabling flags.
2. Copy LiveKit and Egress example configs outside the repository, restrict access to the service identities, generate matching random API credentials (secret at least 32 UTF-8 bytes). Never commit actual config or credentials.
3. Set KIAN_CLASSROOM_REDIS_IMAGE, KIAN_CLASSROOM_LIVEKIT_IMAGE, KIAN_CLASSROOM_EGRESS_IMAGE and KIAN_CLASSROOM_S3_IMAGE to tested pinned images. Set KIAN_CLASSROOM_CONFIG and KIAN_CLASSROOM_EGRESS_CONFIG to absolute private config paths. Set KIAN_CLASSROOM_CAPTURE_DIR to a dedicated writable Egress directory, mounted read-only by the API at CaptureImportRoot. Set KIAN_CLASSROOM_S3_USER and KIAN_CLASSROOM_S3_PASSWORD to disposable test credentials.
4. Run docker compose -f deploy/classroom/compose.yaml -f deploy/classroom/compose.integration.yaml config --quiet, then the same command with up -d. Do not publish the output of config (it may contain secrets). Use ps and restricted logs to diagnose startup. Redis health is checked; Egress and S3 readiness must be independently verified.
5. Provision a private test bucket in S3, block anonymous access, configure incomplete multipart lifecycle expiry and application credentials limited to that bucket. Do not use root credentials in the API. Verify the API storage router targets this bucket. Host S3 endpoint is loopback port 19000; containers use s3:9000.
6. Verify selected Egress release config, Chromium requirements and canonical file output mapping beneath /captures. No privileged mode or SYS_ADMIN is granted by default. If the release cannot operate under these restrictions, stop and review isolation rather than silently elevating privileges.
7. Set up a trusted HTTPS admin route and WSS client route, plus authenticated webhook delivery over TLS. The loopback bindings are not a public WebRTC deployment; production ICE/TURN, certificate, network policy and capacity planning are separate requirements.

## Acceptance checklist (all must be witnessed before production)
- [ ] Student and instructor admission, revoked user denial, room close, end-of-session removal, cross-tenant denial.
- [ ] Real signed provider events and actual Egress request/response compatibility; verify exact canonical output filename and reported bytes.
- [ ] Capture start, stop, terminal event and import with a synthetic recording; check SHA-256 and normal media validation.
- [ ] Kill/restart during multipart transfer, resume with same upload ID, check quota and one outbox event.
- [ ] Lost completion response, missing source, wrong digest, expired upload, versioned bucket and concurrent workers fail safely.
- [ ] Withdraw/expire recording; new access denied, private draft archived; signed URL lifetime bounded; verify DRM/watermark deny.
- [ ] Confirm backup/restore, private logs, storage isolation, monitoring/alerts and manual reconciliation procedures.

All application capture/archive/recovery flags remain disabled until their acceptance tests pass. No automatic deletion of completed originals. Never treat a green compose configuration check as a successful provider integration. Stop with docker compose down (without -v to retain test storage). Explicitly review data before removing volumes.
