#!/usr/bin/env python3
"""Guarded orchestration of an isolated staging installation; never installs host packages."""
import argparse
import os
import re
import subprocess
import sys
from pathlib import Path
from preflight import validate, KEYS
from migrate import inventory

HERE = Path(__file__).resolve().parent
PINS = {
    "KianFrontAdmin": "ed3098e2428c7d8b408491353f7e050a1437479d",
    "KianFrontMedia": "73696a4a9adbacfd607739aed11be68d35b96d13",
    "KianFrontLearning": "84ab6a5f805ba02b2e9ddcfe566a95103ef77d24",
}

def run(args, env=None, timeout=120, capture=False):
    # Never print command arguments or environment, which can contain credentials.
    result = subprocess.run(args, env=env, timeout=timeout, check=False,
                            stdout=subprocess.PIPE if capture else None,
                            stderr=subprocess.PIPE if capture else None, text=True)
    if result.returncode:
        raise RuntimeError("Installation command failed; inspect the private deployment logs.")
    return result.stdout.strip() if capture else ""

def parse_connection(value):
    fields = {}
    for part in value.split(";"):
        if not part.strip():
            continue
        if "=" not in part:
            raise ValueError("Invalid connection string.")
        key, val = part.split("=",1)
        key = key.strip().lower()
        if key in fields:
            raise ValueError("Duplicate connection string field.")
        fields[key] = val.strip()
    allowed = {"server","database","user id","password","encrypt","trustservercertificate","connect timeout","multipleactiveresultsets"}
    if not set(fields) <= allowed or fields.get("encrypt","").lower()!="true" or fields.get("trustservercertificate","false").lower()!="false":
        raise ValueError("Only explicit encrypted SQL settings with trusted certificates are permitted.")
    if not re.fullmatch(r"[A-Za-z0-9_.-]+(?:,[0-9]{1,5})?",fields.get("server","")):
        raise ValueError("Invalid SQL endpoint.")
    if not re.fullmatch(r"KianStaging[A-Za-z0-9_]{1,64}",fields.get("database","")):
        raise ValueError("Dedicated staging database required.")
    if not fields.get("user id") or not fields.get("password"):
        raise ValueError("Database credentials required.")
    return fields

def check_sources(values):
    root = Path(values["KIAN_SOURCE_ROOT"])
    for name, revision in PINS.items():
        path = root / name
        if run(["git","-C",str(path),"rev-parse","HEAD"],capture=True)!=revision:
            raise ValueError("Unexpected source revision: "+name)
        if run(["git","-C",str(path),"status","--porcelain","--untracked-files=all"],capture=True):
            raise ValueError("Source checkout not clean: "+name)

def plan(values):
    errors = validate(values)
    if errors:
        raise ValueError("; ".join(errors))
    conns = {k:parse_connection(values["KIAN_"+k+"_SQL"]) for k in KEYS}
    check_sources(values)
    migration_server = values.get("KIAN_MIGRATION_SERVER","")
    if not re.fullmatch(r"[A-Za-z0-9_.-]+(?:,[0-9]{1,5})?",migration_server):
        raise ValueError("Explicit migration server endpoint required.")
    # Same database name is not proof of server identity. Operator must verify both
    # host and container endpoints refer to the intended isolated SQL instance.
    if any(x["server"]!=migration_server for x in conns.values()):
        raise ValueError("All runtime and migration SQL endpoints must match in this pilot.")
    return [(x["context"],conns[x["context"].upper()]["database"]) for x in inventory()]

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--apply",action="store_true")
    p.add_argument("--confirm",default="")
    args=p.parse_args()
    values=dict(os.environ)
    contexts=plan(values)
    compose=["docker","compose","-f",str(HERE/"compose.yaml")]
    run(compose+["config","--quiet"],env=values)
    for ctx,db in contexts:
        print(ctx+": "+db)
    if not args.apply:
        print("Plan validated; no migration or container startup performed.")
        return
    if args.confirm!="KIAN-STAGING-ONLY":
        raise ValueError("Explicit --confirm KIAN-STAGING-ONLY required.")
    if not values.get("KIAN_BOOTSTRAP_PASSWORD") or not values.get("KIAN_BOOTSTRAP_PHONE"):
        raise ValueError("Initial administrator credentials required for first install.")
    if not values.get("KIAN_MIGRATION_USER") or not values.get("SQLCMDPASSWORD"):
        raise ValueError("Dedicated migration principal required.")
    if run(compose+["ps","--all","--quiet"],env=values,capture=True):
        raise ValueError("Existing staging containers found. First-install command refuses updates.")
    # Build every image before modifying the databases.
    run(compose+["build"],env=values,timeout=3600)
    for ctx,db in contexts:
        run([sys.executable,str(HERE/"apply-migrations.py"),"--context",ctx,
             "--database",db,"--server",values["KIAN_MIGRATION_SERVER"],
             "--user",values["KIAN_MIGRATION_USER"],"--apply","--confirm-database",db],env=values,timeout=7200)
    # Migration credential is not needed by the runtime.
    runtime={k:v for k,v in values.items() if k not in ("SQLCMDPASSWORD","KIAN_MIGRATION_USER")}
    run(compose+["up","-d","--no-build"],env=runtime,timeout=300)
    print("Containers requested. Run healthcheck.py; successful startup is not yet certified.")

if __name__=="__main__":
    try:
        main()
    except (ValueError,RuntimeError,OSError,subprocess.TimeoutExpired) as exc:
        print(str(exc) if isinstance(exc,(ValueError,RuntimeError)) else "Installation interrupted; inspect state before retry.",file=sys.stderr)
        sys.exit(1)
