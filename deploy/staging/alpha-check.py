#!/usr/bin/env python3
"""Read-only alpha readiness checks. No deployment, migration or credential output."""
import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path
from install import plan, PINS
from healthcheck import check

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
BASE = ["docker", "compose", "-f", str(HERE / "compose.yaml")]
MEDIA = BASE + ["-f", str(HERE / "compose.media.yaml")]
SERVICES = ("gateway", "authorization", "radio", "admin", "media", "learning")
MEDIA_SERVICES = ("redis", "rabbitmq", "media-worker")

def command(args):
    result = subprocess.run(args, capture_output=True, text=True, timeout=60, check=False)
    if result.returncode:
        raise RuntimeError("Read-only command failed; inspect private operator logs.")
    return result.stdout.strip()

def parse_ps(raw):
    if not raw.strip():
        return []
    try:
        parsed = json.loads(raw)
    except json.JSONDecodeError:
        parsed = [json.loads(line) for line in raw.splitlines() if line.strip()]
    if isinstance(parsed, dict):
        parsed = [parsed]
    if not isinstance(parsed, list) or any(not isinstance(row, dict) for row in parsed):
        raise ValueError("Unexpected Compose status format.")
    return parsed

def service_status(rows, expected):
    result = {}
    for name in expected:
        matches = [row for row in rows if row.get("Service") == name]
        result[name] = len(matches) == 1 and matches[0].get("State") == "running" and (
            matches[0].get("Health") == "healthy" if name in ("redis", "rabbitmq")
            else matches[0].get("Health", "") in ("", "healthy", None))
    return result

def disk_status(path, minimum_bytes):
    if not isinstance(minimum_bytes, int) or minimum_bytes <= 0:
        raise ValueError("Positive free-space threshold required.")
    stat = os.statvfs(path)
    return stat.f_bavail * stat.f_frsize >= minimum_bytes

def verify_evidence(manifest, evidence):
    """Operator attestations bind to one exact backend and three frontend revisions."""
    if not isinstance(manifest, dict) or not isinstance(evidence, dict):
        raise ValueError("Invalid evidence document.")
    sha = manifest.get("gitCommit", "")
    if not isinstance(sha, str) or not re.fullmatch(r"[0-9a-f]{40}", sha):
        raise ValueError("Invalid manifest revision.")
    if evidence.get("gitCommit") != sha or manifest.get("frontendRevisions") != PINS or evidence.get("frontendRevisions") != PINS:
        raise ValueError("Evidence must match exact release revisions.")
    required = ("authenticated_portals", "trusted_https", "media_upload_process_play",
                "object_restore", "sql_restore_offhost", "worker_disk_quota",
                "rollback_rehearsal", "operator_security_review")
    checks = evidence.get("checks")
    if not isinstance(checks, dict):
        raise ValueError("Missing acceptance checks.")
    return {key: isinstance(checks.get(key), dict) and checks[key].get("passed") is True
            and isinstance(checks[key].get("reference"), str)
            and bool(checks[key]["reference"].strip()) for key in required}

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--runtime", action="store_true")
    p.add_argument("--media", action="store_true")
    p.add_argument("--manifest", type=Path)
    p.add_argument("--evidence", type=Path)
    args = p.parse_args()
    if bool(args.manifest) != bool(args.evidence):
        p.error("Provide both manifest and evidence.")
    plan(os.environ)
    compose = MEDIA if args.media else BASE
    command(compose + ["config", "--quiet"])
    results = {"configuration": True}
    if args.media:
        command([sys.executable, str(HERE / "media-preflight.py")])
        results["media_configuration"] = True
    if args.runtime:
        results.update(service_status(parse_ps(command(compose + ["ps", "--all", "--format", "json"])),
                                      SERVICES + (MEDIA_SERVICES if args.media else ())))
        for port, route, code, name in ((5000, "/gateway/tenants/", 401, None),
                (3000, "/api/healthz", 200, "admin"), (3001, "/api/healthz", 200, "portal"),
                (3002, "/api/healthz", 200, "learning")):
            results["http_" + (name or "gateway")] = check(port, route, code, name)
        if args.media:
            # Free space inside the worker mount is a warning threshold, NOT a quota.
            raw = command(compose + ["exec", "-T", "media-worker", "df", "-Pk", "/media-work"])
            fields = raw.splitlines()[-1].split()
            results["worker_free_space"] = int(fields[3]) >= 10 * 1024 * 1024
    if args.manifest:
        manifest = json.loads(args.manifest.read_text())
        evidence = json.loads(args.evidence.read_text())
        if manifest.get("gitCommit") != command(["git", "-C", str(ROOT), "rev-parse", "HEAD"]):
            raise ValueError("Manifest does not match checked-out backend.")
        results.update(verify_evidence(manifest, evidence))
    print(json.dumps({"checks": results, "allRequestedChecksPassed": all(results.values()),
                      "productionCertified": False}, indent=2))
    return 0 if all(results.values()) else 1

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, RuntimeError, OSError, subprocess.TimeoutExpired, IndexError, TypeError):
        print("Alpha check failed; verify private configuration and evidence.", file=sys.stderr)
        sys.exit(1)
