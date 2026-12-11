#!/usr/bin/env bash
set -Eeuo pipefail
umask 077
MODE="\${1:-}"
BUNDLE="$(cd "$(dirname "\${BASH_SOURCE[0]}")" && pwd)"
ENV_FILE="\${KIAN_ENV_FILE:-/etc/kian/kian.env}"
CONFIRM="\${KIAN_OFFLINE_CONFIRM:-}"
COMPOSE=(docker compose --env-file "$ENV_FILE" -f "$BUNDLE/deploy/staging/compose.yaml" -f "$BUNDLE/deploy/staging/compose.media.yaml" -f "$BUNDLE/compose.offline.json")
fail(){ echo "Offline deployment stopped: $1" >&2; exit 1; }
[[ "$MODE" == "install" || "$MODE" == "update" || "$MODE" == "rollback" ]] || fail "Usage: offline-install.sh install|update|rollback"
[[ "$CONFIRM" == "KIAN-OFFLINE-$MODE" ]] || fail "Set KIAN_OFFLINE_CONFIRM=KIAN-OFFLINE-$MODE explicitly."
[[ -f "$ENV_FILE" && ! -L "$ENV_FILE" ]] || fail "Protected environment file missing or symlink."
[[ "$(stat -c '%a' "$ENV_FILE")" == "600" || "$(stat -c '%a' "$ENV_FILE")" == "400" ]] || fail "Environment file must have mode 600 or 400."
command -v docker >/dev/null || fail "Docker Engine is not installed; install from the offline OS package bundle first."
docker info >/dev/null 2>&1 || fail "Docker daemon unavailable."
docker compose version >/dev/null 2>&1 || fail "Docker Compose plugin unavailable."
[[ "$(uname -m)" == "x86_64" ]] || fail "Bundle requires Linux amd64."
python3 - "$BUNDLE" <<'PY'
import hashlib,json,sys
from pathlib import Path
root=Path(sys.argv[1]);m=json.loads((root/"manifest.json").read_text())
if m.get("schemaVersion")!=2 or m.get("platform")!="linux/amd64":raise SystemExit("Unsupported bundle")
for name,expected in m["sha256"].items():
 p=root/name
 if p.is_symlink() or not p.is_file():raise SystemExit("Missing or unsafe bundle file")
 if hashlib.sha256(p.read_bytes()).hexdigest()!=expected:raise SystemExit("Bundle integrity check failed: "+name)
if hashlib.sha256((root/"manifest.json").read_bytes()).hexdigest()!=next((x.split()[0] for x in (root/"SHA256SUMS").read_text().splitlines() if x.endswith("  manifest.json")),None):raise SystemExit("Manifest checksum mismatch")
PY
[[ -d "\${KIAN_MEDIA_WORKSPACE:-/srv/kian/media-work}" ]] || fail "Dedicated media workspace directory missing."
docker load -i "$BUNDLE/images.tar"
[[ -f "$BUNDLE/deploy/staging/compose.media-workspace.yaml" ]] && COMPOSE+=(-f "$BUNDLE/deploy/staging/compose.media-workspace.yaml")
"\${COMPOSE[@]}" config --quiet
if [[ "$MODE" == "install" ]]; then
 [[ -z "$("\${COMPOSE[@]}" ps --all --quiet)" ]] || fail "Existing containers detected; refusing first install."
elif [[ -n "$("\${COMPOSE[@]}" ps --all --quiet)" ]]; then
 echo "Existing stack detected. Ensure verified SQL and object backups exist before continuing."
else fail "$MODE requires an existing stack."; fi
if [[ "$MODE" == "rollback" ]]; then fail "Rollback requires a previously verified bundle and DBA-approved restore/compatibility plan; automatic schema downgrade is prohibited."; fi
"\${COMPOSE[@]}" up -d --no-build --pull never
python3 "$BUNDLE/deploy/staging/healthcheck.py"
echo "Compose requested and local health checks passed. End-to-end production acceptance remains required."
