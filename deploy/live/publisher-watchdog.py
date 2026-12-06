#!/usr/bin/env python3
"""Private MediaMTX watchdog. Run under a supervisor that stops MediaMTX if this process exits."""
import json
import os
import re
import time
import urllib.request
import urllib.error
import uuid

PATH = re.compile(r"live/[0-9a-f]{32}/[0-9a-f]{32}/[0-9a-f]{32}")
TYPES = {"rtmpConn": "rtmpconns", "srtConn": "srtconns"}
OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))
CONTROL = os.environ.get("KIAN_MTX_CONTROL", "http://127.0.0.1:9997").rstrip("/")
CHECK = os.environ["KIAN_MTX_CHECK_URL"]

def request(url, method="GET", data=None):
    req = urllib.request.Request(url, data=data, method=method,
        headers={"Content-Type": "application/json"})
    with OPENER.open(req, timeout=2) as response:
        return response.status, response.read(1024 * 1024 + 1)

def authorized(path, connection, ready):
    try:
        status, _ = request(CHECK, "POST", json.dumps({"path": path, "id": connection, "ready": ready is True}).encode())
        return status == 204
    except (OSError, urllib.error.URLError, ValueError):
        return False

def sweep():
    # Bound one scan; refuse truncated snapshots instead of silently skipping publishers.
    _, raw = request(CONTROL + "/v3/paths/list?itemsPerPage=1000&page=0")
    if len(raw) > 1024 * 1024:
        raise RuntimeError("control response oversized")
    page = json.loads(raw)
    if page.get("pageCount", 0) > 1:
        raise RuntimeError("control inventory exceeds pilot capacity")
    items = page["items"] or []
    if len(items) > 16:
        raise RuntimeError("pilot capacity exceeded")
    deadline = time.monotonic() + 8
    for item in items:
        if time.monotonic() >= deadline:
            raise RuntimeError("watchdog sweep deadline exceeded")
        source = item.get("source")
        if not source:
            continue
        path = item.get("name", "")
        kind = source.get("type")
        connection = str(uuid.UUID(source["id"]))
        if kind not in TYPES:
            raise RuntimeError("unexpected source type")
        if PATH.fullmatch(path) and authorized(path, connection, item.get("ready")):
            continue
        try:
            request(CONTROL + "/v3/" + TYPES[kind] + "/kick/" + connection, "POST", b"")
        except urllib.error.HTTPError as error:
            if error.code != 404:
                raise

if __name__ == "__main__":
    while True:
        sweep()
        time.sleep(2)
