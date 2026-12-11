#!/usr/bin/env python3
"""Restore a verified backup only to a new, isolated KianRestoreTest_* database."""
import argparse,json,os,re,subprocess,sys
from pathlib import Path,PurePosixPath
from backup import parse_connection,sqlcmd,sql_literal,safe_sql_dir,sha256_file
TARGET_RE=re.compile(r"KianRestoreTest_[A-Za-z0-9_]{1,48}\Z")
FILE_RE=re.compile(r"KianStaging[A-Za-z0-9_]{1,64}_[0-9]{8}T[0-9]{6}Z\.bak\Z")
def safe_restore_dir(value):
    p=PurePosixPath(value)
    if not p.is_absolute() or ".." in p.parts or not re.fullmatch(r"/[A-Za-z0-9_./-]+",value): raise ValueError("SQL Server restore directory must be an absolute, normalized path.")
    return str(p)
def load_manifest(path,host_dir,source):
    manifest_path=Path(path).resolve()
    if manifest_path.is_symlink() or manifest_path.parent!=host_dir or not manifest_path.name.startswith("kian-backup-") or not manifest_path.name.endswith(".json"): raise ValueError("Manifest must be inside the configured backup directory.")
    manifest=json.loads(manifest_path.read_text(encoding="utf-8"))
    if manifest.get("schemaVersion")!=1 or not isinstance(manifest.get("databases"),list): raise ValueError("Unsupported backup manifest.")
    entries=[x for x in manifest["databases"] if x.get("database")==source]
    if len(entries)!=1: raise ValueError("Source database is not uniquely present in the manifest.")
    entry=entries[0]; filename=entry.get("file","")
    if not FILE_RE.fullmatch(filename): raise ValueError("Invalid backup filename.")
    backup_file=host_dir/filename
    if backup_file.is_symlink() or not backup_file.is_file() or backup_file.stat().st_size!=entry.get("sizeBytes") or sha256_file(backup_file)!=entry.get("sha256"): raise ValueError("Backup file size or SHA-256 does not match the manifest.")
    if entry.get("verified") is not True: raise ValueError("Backup was not SQL-verified.")
    return manifest,entry,backup_file
def filelist(connection,sql_path):
    output=sqlcmd(connection,"RESTORE FILELISTONLY FROM DISK="+sql_literal(sql_path)+";",separator="\t"); files=[]
    for line in output.splitlines():
        parts=line.split("\t")
        if len(parts)<7: continue
        logical=parts[0].strip(); kind=parts[2].strip(); file_id=parts[6].strip()
        if kind not in ("D","L"): raise ValueError("Unsupported SQL Server file type; manual DBA restore required.")
        if logical and file_id.isdigit() and int(file_id)>0: files.append((logical,kind,int(file_id)))
    if not files: raise ValueError("Could not safely read SQL Server backup file list.")
    return files
def main():
    p=argparse.ArgumentParser(); p.add_argument("--manifest",required=True); p.add_argument("--source-database",required=True); p.add_argument("--target-database",required=True); p.add_argument("--apply",action="store_true"); p.add_argument("--confirm",default="")
    args=p.parse_args()
    if not TARGET_RE.fullmatch(args.target_database): raise ValueError("Restore target must use KianRestoreTest_* naming.")
    host_value=os.environ.get("KIAN_BACKUP_HOST_DIR","")
    if not host_value: raise ValueError("KIAN_BACKUP_HOST_DIR is required.")
    host_dir=Path(host_value).resolve()
    if not host_dir.is_absolute() or not host_dir.is_dir(): raise ValueError("Configured backup host directory is unavailable.")
    manifest,entry,_=load_manifest(args.manifest,host_dir,args.source_database)
    connection=parse_connection(os.environ.get("KIAN_BACKUP_SQL",""),"master")
    if connection["server"].lower()!=str(manifest.get("server","")).lower(): raise ValueError("Restore server must match backup manifest.")
    sql_dir=safe_sql_dir(os.environ.get("KIAN_BACKUP_SQL_DIR","")); data_dir=safe_restore_dir(os.environ.get("KIAN_RESTORE_DATA_DIR","")); log_dir=safe_restore_dir(os.environ.get("KIAN_RESTORE_LOG_DIR",""))
    sql_backup=str(PurePosixPath(sql_dir)/entry["file"])
    sqlcmd(connection,"IF DB_ID("+sql_literal(args.target_database)+") IS NOT NULL THROW 51000,'Restore target already exists',1; SELECT 1;")
    if not args.apply: print("Validated backup integrity and isolated restore plan; no SQL changes performed."); return
    if args.confirm!="KIAN-RESTORE-NEW-DB": raise ValueError("Explicit --confirm KIAN-RESTORE-NEW-DB required.")
    sqlcmd(connection,"RESTORE VERIFYONLY FROM DISK="+sql_literal(sql_backup)+" WITH CHECKSUM;")
    files=filelist(connection,sql_backup); moves=[]; data_index=0
    for logical,kind,file_id in files:
        if kind=="D":
            data_index+=1; ext=".mdf" if data_index==1 else ".ndf"; folder=data_dir
        else: ext=".ldf"; folder=log_dir
        destination=str(PurePosixPath(folder)/(args.target_database+"_"+str(file_id)+ext))
        moves.append("MOVE "+sql_literal(logical)+" TO "+sql_literal(destination))
    query=("RESTORE DATABASE ["+args.target_database+"] FROM DISK="+sql_literal(sql_backup)+" WITH FILE=1,"+",".join(moves)+",CHECKSUM,RECOVERY,STATS=5;")
    sqlcmd(connection,query,timeout=86400)
    sqlcmd(connection,"DBCC CHECKDB ("+sql_literal(args.target_database)+") WITH NO_INFOMSGS,ALL_ERRORMSGS; IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name="+sql_literal(args.target_database)+" AND state_desc='ONLINE') THROW 51000,'Restored database is not online',1;",timeout=86400)
    print("Restore completed into isolated database "+args.target_database+"; DBCC CHECKDB passed. Database retained for operator inspection.")
if __name__=="__main__":
    try: main()
    except (ValueError,RuntimeError,OSError,subprocess.TimeoutExpired,json.JSONDecodeError) as exc:
        print(str(exc) if isinstance(exc,(ValueError,RuntimeError)) else "Restore interrupted; do not retry or drop databases until SQL Server state is inspected.",file=sys.stderr); sys.exit(1)
