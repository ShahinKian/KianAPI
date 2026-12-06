#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
# Configuration-only fixture: no pulls, real credentials, or running containers.
export KIAN_CLASSROOM_REDIS_IMAGE=redis:fixture
export KIAN_CLASSROOM_LIVEKIT_IMAGE=livekit/livekit-server:fixture
export KIAN_CLASSROOM_EGRESS_IMAGE=livekit/egress:fixture
export KIAN_CLASSROOM_S3_IMAGE=minio/minio:fixture
export KIAN_CLASSROOM_CONFIG="$PWD/deploy/classroom/livekit.example.yaml"
export KIAN_CLASSROOM_EGRESS_CONFIG="$PWD/deploy/classroom/egress.example.yaml"
export KIAN_CLASSROOM_CAPTURE_DIR=/tmp/kian-classroom-fixture
export KIAN_CLASSROOM_S3_USER=fixture-user
export KIAN_CLASSROOM_S3_PASSWORD=fixture-password-not-a-secret
file="$(mktemp)"
trap 'rm -f "$file"' EXIT
docker compose -f deploy/classroom/compose.yaml -f deploy/classroom/compose.integration.yaml config --format json > "$file"
python3 - "$file" <<'PY'
import json,sys
c=json.load(open(sys.argv[1]))
s=c["services"]
assert set(s)=={"redis","livekit","egress","s3"}
for name,svc in s.items():
    assert not svc.get("privileged",False), name
    assert svc.get("network_mode")!="host", name
    assert not svc.get("cap_add"), name
    for port in svc.get("ports",[]):
        assert port.get("host_ip")=="127.0.0.1", (name,port)
assert not s["redis"].get("ports")
assert not s["egress"].get("ports")
assert s["redis"]["healthcheck"]["test"]==["CMD","redis-cli","ping"]
assert s["egress"]["depends_on"]["redis"]["condition"]=="service_healthy"
assert any(v["target"]=="/captures" and not v.get("read_only",False) for v in s["egress"]["volumes"])
assert any(v["target"]=="/etc/egress.yaml" and v.get("read_only") for v in s["egress"]["volumes"])
print("Classroom integration compose isolation checks passed")
PY
