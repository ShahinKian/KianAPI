#!/usr/bin/env python3
"""Provision dedicated local module databases through the audited staging journal."""
import argparse
import importlib.util
import os
from pathlib import Path
import re
import subprocess
import sys

STAGING = Path(__file__).resolve().parents[1] / "staging"
sys.path.insert(0, str(STAGING))
from migrate import inventory
spec = importlib.util.spec_from_file_location("migration_runner", STAGING / "apply-migrations.py")
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)

PREFIX = re.compile(r"KianStagingLocal[A-Za-z0-9_]{0,30}\Z")

def plan(prefix):
    if not PREFIX.fullmatch(prefix):
        raise ValueError("Use a dedicated KianStagingLocal prefix.")
    result = []
    for entry in inventory():
        key = entry["context"]
        db = prefix + key
        header, checks = runner.build(key, db, entry["files"])
        result.append((key, db, header, checks))
    return result

def execute(args, db, sql):
    command = ["sqlcmd", "-S", args.server, "-d", db, "-N", "-b", "-I", "-x",
               "-f", "65001", "-l", "15", "-t", "120", "-h", "-1", "-W"]
    if args.integrated:
        command += ["-E"]
    else:
        if not os.environ.get("SQLCMDPASSWORD"):
            raise ValueError("SQLCMDPASSWORD must be supplied in the process environment.")
        command += ["-U", args.user]
    if args.trust_server_certificate:
        command.append("-C")
    result = subprocess.run(command, input=sql.encode("utf-8"), stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, timeout=240, check=False)
    if result.returncode:
        raise RuntimeError(f"{db}: SQL command rejected or interrupted. Inspect the migration journal before retrying.")
    return result.stdout.decode("utf-8", errors="replace")

def provision(args, entries, invoke=execute):
    if not args.apply or args.confirm_prefix != args.prefix:
        raise ValueError("Explicit matching prefix confirmation is required to apply.")
    for key, db, header, checks in entries:
        # Database names come only from the strict prefix and reviewed context inventory.
        sql = f"SET NOCOUNT ON; IF DB_ID(N'{db}') IS NULL EXEC(N'CREATE DATABASE [{db}]');\nGO\n"
        invoke(args, "master", sql)
        runner.apply_plan(key, header, checks, lambda text: invoke(args, db, text))

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--prefix", default="KianStagingLocal")
    p.add_argument("--server", required=True)
    group = p.add_mutually_exclusive_group(required=True)
    group.add_argument("--integrated", action="store_true")
    group.add_argument("--user")
    p.add_argument("--trust-server-certificate", action="store_true",
                   help="Local development only: allow self-signed SQL TLS certificate.")
    p.add_argument("--apply", action="store_true")
    p.add_argument("--confirm-prefix")
    args = p.parse_args()
    entries = plan(args.prefix)
    for key, db, _, checks in entries:
        print(f"{key}: {db} ({len(checks)} migrations)", flush=True)
    if not args.apply:
        print("Plan only. No database connections or writes were made.")
        return
    provision(args, entries)
    print("All module migration journals verified. No existing data was deleted.")

if __name__ == "__main__":
    try:
        main()
    except (ValueError, RuntimeError, OSError, subprocess.TimeoutExpired) as e:
        print(str(e) if isinstance(e, (ValueError, RuntimeError)) else "SQL tool unavailable or timed out; inspect journal before retry.", file=sys.stderr)
        sys.exit(1)
