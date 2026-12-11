# Offline deployment policy (mandatory for dedicated host)
The target host has no public internet. Build and pull all reviewed images on a connected Linux amd64 preparation machine. Transfer via SFTP or a trusted removable medium; compare checksums against an independently trusted manifest. Never put runtime secrets in image archives. Internal SQL, object storage, DNS, time and HTTPS must remain reachable on the private network.

## Image bundle
Use the pinned clean backend and frontend checkouts, review image provenance, run the base and media Compose build/pull on the preparation machine, then run:
    python3 deploy/staging/offline-bundle.py export /path/to/new-bundle
Transfer the bundle and exact deployment source separately. On target:
    python3 deploy/staging/offline-bundle.py verify /path/to/bundle
    python3 deploy/staging/offline-bundle.py load /path/to/bundle --confirm KIAN-OFFLINE-LOAD
Use the generated overlay as the last Compose file and always use up --no-build --pull never after database migration and operator preflight. Existing online install.py still builds images and MUST NOT be used in apply mode on an offline host. Offline image loading does not install or start services. Export checks local image IDs, not provenance from the source checkout; build from pinned reviewed sources first. Checksum metadata is not a digital signature.

## External prerequisites
Docker Engine, Compose, Python, sqlcmd, SQL Server, reverse proxy, certificates and S3-compatible storage are provisioned separately. Collect exact distro/architecture-specific packages and dependencies on a matching online system, including trusted CA and offline package metadata. MinIO is optional: choose an approved, obtainable, supported S3 provider image/binary, verify its origin and transfer it as a separate archive. Do not assume the unavailable MinIO tag can be downloaded. No external SaaS is required for core operation; optional internet-dependent integrations remain disabled.

## Updates and recovery
Keep previous bundle, verified backups, source revision, immutable image IDs and private settings. Never pull on target or prune previous images before acceptance. Use the guarded rollback procedure in ALPHA-RUNBOOK.md. Full offline installer orchestration and disconnected end-to-end acceptance remain release gates.
