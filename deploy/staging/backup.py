#!/usr/bin/env python3
"""Guarded SQL Server full-backup runner. Default mode is plan-only."""
import argparse,hashlib,json,os,re,subprocess,sys
from datetime import datetime,timezone
from pathlib import Path,PurePosixPath
CONTEXTS=("AUTH","RADIO","ACCESSCONTROL","ADVERTISING","COMMERCIAL","LEARNING","LIBRARY","MEDIA","NOTIFICATIONS","PORTAL","STREAMING","TENANTPROFILE")
ALLOWED={"server","database","user id","password","encrypt","trustservercertificate","connect timeout","multipleactiveresultsets"}
SERVER_RE=re.compile(r"[A-Za-z0-9_.-]+(?:,[0-9]{1,5})?\Z")
DB_RE=re.compile(r"KianStaging[A-Za-z0-9_]{1,64}\Z")
def fields(raw):
    result={}
    for item in raw.split(";"):
        if not item.strip(): continue
        if "=" not in item: raise ValueError("Invalid SQL connection string.")
        key,value=item.split("=",1); key=key.strip().lower()
        if key in result: raise ValueError("Duplicate SQL connection field.")
        result[key]=value.strip()
    if not set(result)<=ALLOWED: raise ValueError("Unsupported SQL connection setting.")
    return result
def parse_connection(raw,expected_database=None):
    v=fields(raw)
    if not SERVER_RE.fullmatch(v.get("server","")) or not v.get("user id") or not v.get("password"): raise ValueError("SQL backup principal requires server and credentials.")
    if v.get("encrypt","").lower()!="true" or v.get("trustservercertificate","false").lower()!="false": raise ValueError("SQL backup connection must use trusted TLS.")
    if expected_database and v.get("database","").lower()!=expected_database.lower(): raise ValueError("SQL backup principal must connect to master.")
    return v
def sqlcmd(connection,query,separator=None,timeout=86400):
    args=["sqlcmd","-S",connection["server"],"-U",connection["user id"],"-d","master","-b","-V","16","-h","-1","-w","65535","-Q",query]
    if separator is None:
        args.insert(args.index("-Q"),"-W")
    else:
        index=args.index("-Q"); args[index:index]=["-s",separator,"-y","0"]
    env=os.environ.copy(); env["SQLCMDPASSWORD"]=connection["password"]
    result=subprocess.run(args,env=env,text=True,stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=timeout,check=False)
    if result.returncode:
        detail=(result.stdout+"\n"+result.stderr).replace(connection["password"],"[redacted]").strip()
        detail=" ".join(detail.splitlines())[-1200:]
        raise RuntimeError("SQL backup operation failed: "+(detail or "no SQL diagnostic returned"))
    return result.stdout
def sql_literal(value): return "N'"+value.replace("'","''")+"'"
def safe_sql_dir(value):
    p=PurePosixPath(value)
    if not p.is_absolute() or ".." in p.parts or not re.fullmatch(r"/[A-Za-z0-9_./-]+",value): raise ValueError("SQL Server backup directory must be an absolute, normalized path.")
    return str(p)
def sha256_file(path):
    digest=hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda:stream.read(1024*1024),b""): digest.update(chunk)
    return digest.hexdigest()
def plan(values):
    backup=parse_connection(values.get("KIAN_BACKUP_SQL",""),"master"); runtime={}
    for context in CONTEXTS:
        v=fields(values.get("KIAN_"+context+"_SQL","")); db=v.get("database","")
        if not DB_RE.fullmatch(db) or not SERVER_RE.fullmatch(v.get("server","")): raise ValueError("Invalid dedicated staging database for "+context+".")
        if v.get("encrypt","").lower()!="true" or v.get("trustservercertificate","false").lower()!="false": raise ValueError("All staging SQL connections must use trusted TLS.")
        if v["server"].lower()!=backup["server"].lower(): raise ValueError("Backup principal and all databases must use the same SQL Server.")
        runtime[context]=db
    if len({x.lower() for x in runtime.values()})!=len(CONTEXTS): raise ValueError("Every context must have a distinct staging database.")
    sql_dir=safe_sql_dir(values.get("KIAN_BACKUP_SQL_DIR","")); host_dir=Path(values.get("KIAN_BACKUP_HOST_DIR",""))
    if not host_dir.is_absolute(): raise ValueError("Host backup directory must be absolute.")
    host_dir.mkdir(parents=True,exist_ok=True,mode=0o700)
    if not host_dir.is_dir() or not os.access(host_dir,os.W_OK): raise ValueError("Host backup directory must be writable and mounted to SQL Server.")
    return backup,runtime,sql_dir,host_dir.resolve()
def main():
    parser=argparse.ArgumentParser(); parser.add_argument("--apply",action="store_true"); parser.add_argument("--confirm",default="")
    args=parser.parse_args(); backup,databases,sql_dir,host_dir=plan(os.environ)
    if not args.apply:
        print("Validated backup plan for "+str(len(databases))+" staging databases; no SQL changes performed."); return
    if args.confirm!="KIAN-BACKUP-ONLY": raise ValueError("Explicit --confirm KIAN-BACKUP-ONLY required.")
    stamp=datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    manifest={"schemaVersion":1,"createdUtc":datetime.now(timezone.utc).isoformat(),"server":backup["server"],"backupSqlDirectory":sql_dir,"databases":[]}
    for context,db in databases.items():
        filename=f"{db}_{stamp}.bak"; host_file=host_dir/filename
        if host_file.exists(): raise ValueError("Refusing to overwrite an existing backup file.")
        sql_file=str(PurePosixPath(sql_dir)/filename); escaped=sql_literal(sql_file)
        query=(f"IF DB_ID({sql_literal(db)}) IS NULL THROW 51000,'Database missing',1; "
               f"IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name={sql_literal(db)} AND state_desc='ONLINE') THROW 51000,'Database not online',1; "
               f"BACKUP DATABASE [{db}] TO DISK={escaped} WITH COPY_ONLY,CHECKSUM,COMPRESSION,INIT,STATS=5; "
               f"RESTORE VERIFYONLY FROM DISK={escaped} WITH CHECKSUM;")
        try: sqlcmd(backup,query)
        except RuntimeError as exc: raise RuntimeError("Backup failed for "+context+": "+str(exc)) from exc
        if not host_file.is_file() or host_file.stat().st_size<=0: raise RuntimeError("SQL Server backup file is not visible in the mounted host directory.")
        manifest["databases"].append({"context":context,"database":db,"file":filename,"sizeBytes":host_file.stat().st_size,"sha256":sha256_file(host_file),"verified":True})
    name="kian-backup-"+stamp+".json"; target=host_dir/name; temporary=host_dir/(name+".tmp")
    fd=os.open(temporary,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
    with os.fdopen(fd,"w",encoding="utf-8") as stream:
        json.dump(manifest,stream,indent=2); stream.write("\n"); stream.flush(); os.fsync(stream.fileno())
    os.replace(temporary,target)
    print("Backup and SQL RESTORE VERIFYONLY completed for all "+str(len(databases))+" databases."); print("Manifest: "+str(target))
if __name__=="__main__":
    try: main()
    except (ValueError,RuntimeError,OSError,subprocess.TimeoutExpired) as exc:
        if isinstance(exc,(ValueError,RuntimeError)): message=str(exc)
        elif isinstance(exc,subprocess.TimeoutExpired): message="SQL backup command timed out; preserve partial files and inspect SQL Server state."
        else: message=type(exc).__name__+": "+str(exc)
        print(message,file=sys.stderr); sys.exit(1)
