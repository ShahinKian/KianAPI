#!/usr/bin/env python3
"""Check contiguous, unique SQL migration numbers and coverage in disposable runner."""
from pathlib import Path
import re
root = Path(__file__).resolve().parents[2]
runner = (root / "tests/DrmSqlIntegration/run.sh").read_text()
folders = sorted(p for p in (root / "database").iterdir() if p.is_dir())
for folder in folders:
    files = sorted(folder.glob("*.sql"))
    nums = []
    for path in files:
        match = re.fullmatch(r"(\d{3})_[a-z0-9_]+\.sql", path.name)
        if not match:
            raise SystemExit(f"Unexpected migration name: {path}")
        nums.append(int(match[1]))
    if not nums or nums != list(range(1, len(nums)+1)):
        raise SystemExit(f"Missing or duplicate migration number: {folder.name}")
    if f"database/{folder.name}/[0-9][0-9][0-9]_*.sql" not in runner:
        raise SystemExit(f"SQL runner does not cover {folder.name}")
    print(f"{folder.name}: {len(nums)} migrations")
