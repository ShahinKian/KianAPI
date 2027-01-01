#!/usr/bin/env python3
"""Staging-only SQL migration runner. Explicit apply, no automatic recovery from ambiguity."""
import argparse
import hashlib
import os
import re
import subprocess
import sys
from pathlib import Path
from migrate import inventory, ROOT

DB = re.compile(r"KianStaging[A-Za-z0-9_]{1,64}\Z")
FILE = re.compile(r"[0-9]{3}_[A-Za-z0-9_-]+\.sql\Z")
def literal(s):
    return "N'" + s.replace("'", "''") + "'"

def build(context, database, files):
    if not DB.fullmatch(database):
        raise ValueError("Dedicated KianStaging database required")
    # Journal pending is committed before the script. Any failure requires operator
    # reconciliation; never retry a partially committed script automatically.
    lines = [
        ":ON ERROR EXIT",
        "SET NOCOUNT ON; SET XACT_ABORT ON;",
        "IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> "+literal(database)+" THROW 51000, 'Wrong database', 1;",
        "DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'KianStagingMigration', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=10000;",
        "IF @r<0 THROW 51001, 'Migration lock unavailable', 1;",
        "IF OBJECT_ID(N'dbo.KianStagingMigrationJournal',N'U') IS NULL",
        "BEGIN",
        " IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND type IN ('U','V','P','FN','IF','TF','SN','SO')) THROW 51002, 'Unjournaled database is not empty', 1;",
        " CREATE TABLE dbo.KianStagingMigrationJournal (ContextName nvarchar(64) NOT NULL, Version int NOT NULL PRIMARY KEY, FileName nvarchar(260) NOT NULL, Digest char(64) NOT NULL, Completed bit NOT NULL, StartedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), CompletedUtc datetime2 NULL);",
        "END;",
        "GO",
        "IF EXISTS(SELECT 1 FROM dbo.KianStagingMigrationJournal WHERE ContextName<>"+literal(context)+" OR Completed=0) THROW 51003, 'Wrong context or interrupted migration; manual review required', 1;",
        "GO"
    ]
    # Preflight all applied hashes before writing anything.
    checks=[]
    for index, item in enumerate(files,1):
        path=ROOT/item["path"]
        if not FILE.fullmatch(path.name) or not path.resolve().is_relative_to(ROOT.resolve()):
            raise ValueError("Invalid migration path")
        raw=path.read_bytes()
        digest=hashlib.sha256(raw).hexdigest()
        if digest!=item["sha256"]:raise ValueError("Migration changed during planning")
        text=raw.decode("utf-8-sig")
        if re.search(r"(?im)^\s*(?::|!!|USE\s+)",text):
            raise ValueError("Unsupported SQLCMD directive or database switch: "+path.name)
        checks.append((index,path.name,digest,text))
    lines += ["IF EXISTS(SELECT 1 FROM dbo.KianStagingMigrationJournal WHERE Version<1 OR Version>"+str(len(checks))+") THROW 51004, 'Unknown migration version', 1;",
              "IF (SELECT COUNT(*) FROM dbo.KianStagingMigrationJournal)<>ISNULL((SELECT MAX(Version) FROM dbo.KianStagingMigrationJournal),0) THROW 51005, 'Migration history has gaps', 1;"]
    for index,name,digest,_ in checks:
        lines.append(f"IF EXISTS(SELECT 1 FROM dbo.KianStagingMigrationJournal WHERE Version={index} AND (FileName<>{literal(name)} OR Digest<>{literal(digest)})) THROW 51006, 'Applied migration changed', 1;")
    lines.append("GO")
    # sqlcmd cannot conditionally execute GO batches. Generate a separate guarded
    # plan for the requested next version, selected after reading journal state.
    return lines,checks

def invoke(server,user,database,text):
    env=dict(os.environ)
    if not env.get("SQLCMDPASSWORD"):raise ValueError("SQLCMDPASSWORD is required")
    result=subprocess.run(["sqlcmd","-S",server,"-U",user,"-d",database,"-N","-b","-I","-x","-l","15","-t","120","-h","-1","-W"],input=text.encode("utf-8"),stdout=subprocess.PIPE,stderr=subprocess.PIPE,env=env,timeout=240)
    if result.returncode:
        raise RuntimeError("SQL migration rejected or interrupted; inspect journal with deployment operator. No automatic retry.")
    return result.stdout.decode("utf-8",errors="replace")

def apply_plan(context, header, checks, run):
    # Each execution revalidates history under an exclusive session lock.
    while True:
        state=run("\n".join(header+["SELECT 'KIAN_VERSION:'+CONVERT(varchar(12),ISNULL(MAX(Version),0)) FROM dbo.KianStagingMigrationJournal;","GO",""]))
        matches=re.findall(r"(?m)^KIAN_VERSION:(\d+)\s*$",state)
        if len(matches)!=1:raise RuntimeError("Unexpected journal response")
        current=int(matches[0])
        if current==len(checks):
            print(f"{context}: all {current} migrations verified.")
            return
        version,name,digest,text=checks[current]
        guard=f"IF ISNULL((SELECT MAX(Version) FROM dbo.KianStagingMigrationJournal),0)<>{current} THROW 51007, 'Concurrent migration; restart after review', 1;"
        insert=f"INSERT dbo.KianStagingMigrationJournal(ContextName,Version,FileName,Digest,Completed) VALUES({literal(context)},{version},{literal(name)},{literal(digest)},0);"
        done=f"IF @@TRANCOUNT<>0 THROW 51008, 'Unclosed migration transaction', 1;\nUPDATE dbo.KianStagingMigrationJournal SET Completed=1,CompletedUtc=SYSUTCDATETIME() WHERE Version={version} AND Completed=0;\nIF @@ROWCOUNT<>1 THROW 51009, 'Journal update failed', 1;"
        run("\n".join(header+[guard,insert,"GO","SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;","GO",text,"GO",done,"GO",""]))
        print(f"{context}: migration {version} completed.")

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--context",required=True)
    p.add_argument("--database",required=True)
    p.add_argument("--server",required=True)
    p.add_argument("--user",required=True)
    p.add_argument("--apply",action="store_true")
    p.add_argument("--confirm-database")
    args=p.parse_args()
    item=next((x for x in inventory() if x["context"]==args.context),None)
    if item is None:raise ValueError("Unknown context")
    header,checks=build(args.context,args.database,item["files"])
    if not args.apply:
        print(f"Plan: {args.context}, {args.database}, {len(checks)} versioned scripts; no connection made.")
        return
    if args.confirm_database!=args.database:raise ValueError("Explicit matching database confirmation required")
    apply_plan(args.context, header, checks, lambda text: invoke(args.server,args.user,args.database,text))
if __name__=="__main__":
    try:main()
    except (ValueError,RuntimeError,OSError,subprocess.TimeoutExpired) as e:
        print(str(e) if isinstance(e,(ValueError,RuntimeError)) else "Migration process failed or timed out; inspect journal before retry.",file=sys.stderr)
        sys.exit(1)
