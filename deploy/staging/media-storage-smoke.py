#!/usr/bin/env python3
"""Synthetic private S3 backup/readback/restore probe; never touches existing objects."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
from urllib.parse import urlsplit
from uuid import uuid4

def validate(endpoint, source, recovery, allow_local=False):
    u = urlsplit(endpoint)
    local = allow_local and u.scheme == "http" and u.hostname == "127.0.0.1" and u.port == 19000
    if not (u.scheme == "https" or local) or not u.hostname or u.username or u.password or u.query or u.fragment or u.path not in ("", "/"):
        raise ValueError("Require trusted HTTPS storage, or explicit isolated CI loopback.")
    if not all(re.fullmatch(r"kian-alpha-test-[a-z0-9-]{1,40}", b) for b in (source, recovery)) or source == recovery:
        raise ValueError("Require two distinct disposable kian-alpha-test-* buckets.")

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def aws(endpoint, *args):
    env = dict(os.environ, AWS_EC2_METADATA_DISABLED="true", AWS_PAGER="", AWS_CLI_AUTO_PROMPT="off")
    for key in ("AWS_ENDPOINT_URL", "AWS_ENDPOINT_URL_S3"):
        env.pop(key, None)
    result = subprocess.run(["aws", "--endpoint-url", endpoint, "--no-cli-pager", "s3api", *args],
                            env=env, capture_output=True, text=True, timeout=120)
    if result.returncode:
        raise RuntimeError("Storage operation failed: " + args[0])
    return result.stdout

def parse_versioning(raw):
    # AWS CLI emits no stdout for a successful response without modeled fields.
    obj = json.loads(raw) if raw.strip() else {}
    if not isinstance(obj, dict):
        raise ValueError("Invalid bucket versioning response.")
    return obj

def probe(endpoint, source, recovery):
    # Non-versioned, disposable buckets only. Production version recovery is a separate drill.
    for bucket in (source, recovery):
        version = parse_versioning(aws(endpoint, "get-bucket-versioning", "--bucket", bucket, "--output", "json"))
        if version.get("Status") not in (None, "Off"):
            raise ValueError("Versioned or suspended bucket refused.")
    key = "alpha-smoke/" + str(uuid4()) + ".mp4"
    with tempfile.TemporaryDirectory(prefix="kian-alpha-") as temp:
        root = Path(temp)
        original, backup, restored = (root / n for n in ("source.mp4", "backup.mp4", "restored.mp4"))
        subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=c=black:s=320x240:r=25:d=2",
                        "-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-c:v", "libx264", "-threads", "1",
                        "-c:a", "aac", "-shortest", str(original)], check=True, timeout=60)
        sha = digest(original)
        created = []
        try:
            for bucket, path in ((source, original), (recovery, backup)):
                # Track our unique key before the request, including ambiguous responses.
                created.append(bucket)
                aws(endpoint, "put-object", "--bucket", bucket, "--key", key, "--body", str(path),
                    "--content-type", "video/mp4")
                if bucket == source:
                    aws(endpoint, "get-object", "--bucket", source, "--key", key, str(backup))
                    if digest(backup) != sha:
                        raise RuntimeError("Source backup digest mismatch.")
            aws(endpoint, "get-object", "--bucket", recovery, "--key", key, str(restored))
            if digest(restored) != sha:
                raise RuntimeError("Restore digest mismatch.")
            subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-xerror", "-i", str(restored), "-f", "null", "-"],
                           check=True, timeout=60)
        finally:
            failed = False
            for bucket in created:
                try:
                    aws(endpoint, "delete-object", "--bucket", bucket, "--key", key)
                    listing = json.loads(aws(endpoint, "list-objects-v2", "--bucket", bucket, "--prefix", key, "--output", "json"))
                    if any(obj.get("Key") == key for obj in listing.get("Contents", [])):
                        failed = True
                except (RuntimeError, ValueError, OSError, subprocess.TimeoutExpired):
                    failed = True
            if failed:
                raise RuntimeError("Synthetic cleanup incomplete; inspect test bucket prefix " + key)
    print("Synthetic S3 upload, backup, restore, digest and FFmpeg decode passed.")

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--apply", action="store_true")
    p.add_argument("--confirm", default="")
    p.add_argument("--ci-loopback", action="store_true")
    p.add_argument("--ci-fixture", action="store_true")
    args = p.parse_args()
    endpoint = os.environ.get("KIAN_ALPHA_TEST_ENDPOINT", "")
    source = os.environ.get("KIAN_ALPHA_TEST_BUCKET", "")
    recovery = os.environ.get("KIAN_ALPHA_RECOVERY_BUCKET", "")
    validate(endpoint, source, recovery, args.ci_loopback)
    if args.ci_fixture and (not args.ci_loopback or endpoint != "http://127.0.0.1:19000"):
        raise ValueError("CI fixture requires the exact loopback endpoint.")
    if not args.apply:
        print("Synthetic storage plan validated; no remote calls.")
        return
    if args.confirm != "KIAN-SYNTHETIC-ONLY" or not all(os.environ.get(k) for k in ("AWS_ACCESS_KEY_ID", "AWS_SECRET_ACCESS_KEY")):
        raise ValueError("Explicit confirmation and dedicated test credentials required.")
    if args.ci_fixture:
        from moto.server import ThreadedMotoServer
        fixture = ThreadedMotoServer(ip_address="127.0.0.1", port=19000, verbose=False)
        fixture.start()
        try:
            import time
            import urllib.request
            for _ in range(50):
                try:
                    urllib.request.urlopen(endpoint, timeout=2).close()
                    break
                except Exception:
                    time.sleep(0.2)
            else:
                raise RuntimeError("In-process S3 fixture failed to start.")
            for bucket in (source, recovery):
                aws(endpoint, "create-bucket", "--bucket", bucket)
            probe(endpoint, source, recovery)
        finally:
            fixture.stop()
    else:
        probe(endpoint, source, recovery)

if __name__ == "__main__":
    try:
        main()
    except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as exc:
        print(str(exc) if isinstance(exc, (ValueError, RuntimeError)) else "Synthetic probe interrupted.", file=sys.stderr)
        sys.exit(1)
