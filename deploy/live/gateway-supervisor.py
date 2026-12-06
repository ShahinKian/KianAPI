#!/usr/bin/env python3
"""Run the media engine and watchdog as one fail-closed unit, without Docker socket access."""
import os
import signal
import subprocess
import sys
import time
import urllib.request

def main():
    children = []
    stopping = False
    def stop(signum, frame):
        nonlocal stopping
        stopping = True
    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    try:
        children.append(subprocess.Popen(["/mediamtx", "/mediamtx.yml"]))
        # Loopback control endpoint, never published. Wait for readiness before watchdog.
        deadline = time.monotonic() + 10
        while not stopping and children[0].poll() is None:
            try:
                with urllib.request.urlopen("http://127.0.0.1:9997/v3/paths/list", timeout=1) as r:
                    if r.status == 200:
                        break
            except OSError:
                pass
            if time.monotonic() >= deadline:
                return 1
            time.sleep(.2)
        if stopping or children[0].poll() is not None:
            return 1
        children.append(subprocess.Popen([sys.executable, "/opt/kian/publisher-watchdog.py"]))
        while not stopping:
            if any(p.poll() is not None for p in children):
                return 1
            time.sleep(.2)
        return 0
    finally:
        # Stop engine first. No restart without restarting the whole unit.
        for p in children:
            if p.poll() is None:
                p.terminate()
        for p in children:
            try:
                p.wait(timeout=2)
            except subprocess.TimeoutExpired:
                p.kill()
                p.wait()

if __name__ == "__main__":
    sys.exit(main())
