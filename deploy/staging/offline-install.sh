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
python3 "$BUNDLE/deploy/staging/offline-bundle.py" load "$BUNDLE" --confirm KIAN-OFFLINE-LOAD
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
