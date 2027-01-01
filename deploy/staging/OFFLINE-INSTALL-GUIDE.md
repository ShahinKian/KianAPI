# Kian Alpha offline deployment guide (Linux amd64)

## Scope and prerequisites
The archive includes pinned Compose files, application/worker images, the self-contained verifier/loader, a no-pull installer and integrity metadata. It does NOT include Docker Engine/Compose host packages, SQL Server, an S3 provider, DNS/TLS certificates or runtime secrets. Those are separate, version/architecture-matched offline prerequisites. Current SQL Server databases are external. Do not assume MinIO is bundled or required: configure an approved S3-compatible service on the private network. Confirm Linux x86_64/amd64, disk capacity and a dedicated quota-managed media filesystem before proceeding.

## Connected preparation machine
Use a clean Linux amd64 machine with Docker Engine, Compose plugin, Git and Python 3. Put the three clean frontend checkouts at the pinned revisions from install.py, then export KIAN_SOURCE_ROOT=/path/to/sources. Review Dockerfiles and image provenance. From a clean KianAPI checkout:
    python3 deploy/staging/offline-bundle.py export /var/tmp/Kian-Alpha-Offline
The exporter pulls Redis/RabbitMQ and builds application/worker images ONLY on this connected preparation host. It checks frontend pins, exports image TAR, deployment files and SHA-256 manifest. Transfer the entire folder through SFTP or trusted media. Verify manifest hash through an independent trusted channel.

## Target server
Install Docker Engine and Compose plugin from a separately prepared, signed Ubuntu package/dependency bundle matching the target Ubuntu release and architecture. Install Python 3. Do not run apt update or any network pull on target. Provision SQL Server (external, reachable privately), S3-compatible object storage, trusted certificates/DNS, firewall and dedicated media filesystem/quota. Create /etc/kian with root ownership and mode 700; create /etc/kian/kian.env from the reviewed template, set owner root and mode 600. Never upload secrets inside the image archive. The env file must include all required SQL strings, the private JWT key directory (see docs/JWT-AUTHORITY.md) and independent portal session keys, origins, Redis/RabbitMQ and S3 credentials; configure KIAN_MEDIA_WORKSPACE=/srv/kian/media-work and create that dedicated quota-managed directory. Ensure database endpoints and migration credentials are correct and backups are verified. The current installer does not create SQL databases or run migrations.

Verify and load images:
    python3 deploy/staging/offline-bundle.py verify /path/to/Kian-Alpha-Offline
    python3 deploy/staging/offline-bundle.py load /path/to/Kian-Alpha-Offline --confirm KIAN-OFFLINE-LOAD
Copy/retain the deployment bundle at a versioned immutable path such as /opt/kian/releases/<commit>. Run first install only after reviewing Compose config and migration/backup plan:
    sudo env KIAN_ENV_FILE=/etc/kian/kian.env KIAN_OFFLINE_CONFIRM=KIAN-OFFLINE-install bash /opt/kian/releases/<commit>/offline-install.sh install
The installer checks Docker, architecture, protected env, bundle checksums, loads images, validates Compose and starts containers with --no-build --pull never. Then it runs local HTTP health probes. It does not provision OS packages, SQL Server, object storage, certificates, run migrations, configure nginx or certify production. Validate all endpoints and tenant isolation manually.

## Updates and rollback
Prepare a new immutable bundle on connected host and transfer it. Before update, stop writes/worker processing as needed and complete verified SQL plus object backups. Keep previous release and image set. Update uses:
    sudo env KIAN_ENV_FILE=/etc/kian/kian.env KIAN_OFFLINE_CONFIRM=KIAN-OFFLINE-update bash /opt/kian/releases/<new-commit>/offline-install.sh update
No schema downgrade is automated. Rollback is deliberately blocked by the installer until a DBA-approved restore/compatibility plan selects a previous release and restores a consistent database/object snapshot. Never run docker compose down -v, prune images or overwrite backups as part of rollback.

## Remaining acceptance gates
A complete disconnected-host rehearsal is still required. OS package bundle/signature verification, SQL migration, object storage provider backup/restore, authenticated portal checks, upload->queue->worker->HLS playback, tenant isolation, worker quota exhaustion, rollback rehearsal and operator security review remain mandatory before v0.1.0-alpha.
