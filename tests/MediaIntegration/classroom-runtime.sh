#!/usr/bin/env bash
# Explicit operator-run smoke test of an existing isolated pilot. No production data.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
compose=(docker compose -f deploy/classroom/compose.yaml -f deploy/classroom/compose.integration.yaml)
for service in redis livekit egress s3; do
  id="$("${compose[@]}" ps -q "$service")"
  [[ -n "$id" ]] || { echo "$service: missing container"; exit 1; }
  [[ "$(docker inspect --format '{{.State.Running}}' "$id")" == true ]] || { echo "$service: not running"; exit 1; }
done
probe() {
  local name="$1" url="$2"
  for ((i=0;i<30;i++)); do
    if curl --silent --fail --max-time 3 --noproxy '*' "$url" >/dev/null; then
      echo "$name: HTTP reachable"
      return 0
    fi
    sleep 2
  done
  echo "$name: readiness failed" >&2
  return 1
}
[[ "$("${compose[@]}" exec -T redis redis-cli ping | tr -d '\r')" == PONG ]]
echo "redis: PONG"
probe livekit http://127.0.0.1:7880/
probe s3 http://127.0.0.1:19000/minio/health/ready
# Check Redis and local storage from Egress only where the image provides the necessary tools.
# Running alone is NOT proof of successful worker registration or a recording.
echo "egress: container running; recording readiness requires end-to-end Egress acceptance"
echo "Classroom transport smoke passed (not production acceptance)."
