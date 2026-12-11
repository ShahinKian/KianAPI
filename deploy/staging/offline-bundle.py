#!/usr/bin/env python3
"""Export/load prebuilt staging images; never pull or build on the offline target."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys

SERVICES = ("gateway", "authorization", "radio", "admin", "media", "learning", "media-worker", "redis", "rabbitmq")
HERE = Path(__file__).resolve().parent

def run(args, capture=True):
    result = subprocess.run(args, capture_output=capture, text=True, check=True, timeout=7200)
    return result.stdout.strip() if capture else ""

def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()

def inspect_image(tag):
    row = json.loads(run(["docker", "image", "inspect", tag]))[0]
    if row["Os"] != "linux" or row["Architecture"] != "amd64":
        raise ValueError("Bundle requires Linux amd64 images.")
    return row["Id"]

def tags(revision):
    if not re.fullmatch(r"[0-9a-f]{40}", revision):
        raise ValueError("Expected full Git revision.")
    return {s: "kian-offline/" + s + ":" + revision for s in SERVICES}

def overlay(images):
    return {"services": {s: {"image": tag, "pull_policy": "never"} for s, tag in images.items()}}

def verify(root, manifest):
    if manifest.get("schemaVersion") != 1 or manifest.get("platform") != "linux/amd64":
        raise ValueError("Unsupported bundle format.")
    expected = tags(manifest["revision"])
    rows = manifest["images"]
    if set(rows) != set(expected):
        raise ValueError("Incomplete service inventory.")
    for service, tag in expected.items():
        row = rows[service]
        if row["tag"] != tag or not re.fullmatch(r"sha256:[0-9a-f]{64}", row["id"]):
            raise ValueError("Invalid image metadata.")
    for name in ("images.tar", "compose.offline.json"):
        path = root / name
        if not path.is_file() or path.is_symlink() or digest(path) != manifest["sha256"][name]:
            raise ValueError("Bundle checksum mismatch: " + name)
    if json.loads((root / "compose.offline.json").read_text()) != overlay(expected):
        raise ValueError("Unexpected offline overlay.")
    return expected

def export(root):
    revision = run(["git", "-C", str(HERE), "rev-parse", "HEAD"])
    if run(["git", "-C", str(HERE), "status", "--porcelain"]):
        raise ValueError("Export requires clean source checkout.")
    expected = tags(revision)
    root.mkdir(parents=True, exist_ok=False)
    compose = ["docker", "compose", "-f", str(HERE / "compose.yaml"), "-f", str(HERE / "compose.media.yaml")]
    # Use image names from rendered Compose without printing runtime configuration.
    model = json.loads(run(compose + ["config", "--format", "json"]))
    rows = {}
    for s, tag in expected.items():
        source = model["services"][s].get("image") or model["name"] + "-" + s
        image_id = inspect_image(source)
        run(["docker", "tag", image_id, tag])
        rows[s] = {"tag": tag, "id": image_id}
    run(["docker", "save", "-o", str(root / "images.tar"), *expected.values()], capture=False)
    (root / "compose.offline.json").write_text(json.dumps(overlay(expected), indent=2))
    manifest = {"schemaVersion": 1, "platform": "linux/amd64", "revision": revision, "images": rows,
                "sha256": {n: digest(root / n) for n in ("images.tar", "compose.offline.json")}}
    (root / "manifest.json").write_text(json.dumps(manifest, indent=2))
    print("Image export completed. Source/image provenance still requires operator verification.")

def load(root, apply):
    manifest = json.loads((root / "manifest.json").read_text())
    expected = verify(root, manifest)
    if apply:
        run(["docker", "load", "-i", str(root / "images.tar")], capture=False)
        for s, tag in expected.items():
            if inspect_image(tag) != manifest["images"][s]["id"]:
                raise ValueError("Loaded image identity mismatch: " + s)
        print("All required images loaded and verified. No containers started.")
    else:
        print("Bundle checksums and service inventory verified. No images loaded.")

def main():
    p = argparse.ArgumentParser()
    p.add_argument("action", choices=("export", "verify", "load"))
    p.add_argument("directory", type=Path)
    p.add_argument("--confirm", default="")
    a = p.parse_args()
    if a.action == "export":
        export(a.directory.resolve())
    else:
        if a.action == "load" and a.confirm != "KIAN-OFFLINE-LOAD":
            raise ValueError("Explicit confirmation required.")
        load(a.directory.resolve(), a.action == "load")
if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.SubprocessError):
        print("Offline bundle operation failed; inspect local inventory and checksums.", file=sys.stderr)
        sys.exit(1)
