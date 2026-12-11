#!/usr/bin/env python3
"""Generate reviewed migration inventory; never execute SQL against a host."""
import hashlib,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
CONTEXTS={"access-control":"AccessControl","advertising":"Advertising","commercial":"Commercial","learning":"Learning","library":"Library","media":"Media","notifications":"Notifications","portal":"Portal","streaming":"Streaming","tenant-profile":"TenantProfile"}
def inventory():
    result=[]
    for folder,key in CONTEXTS.items():
        files=sorted((ROOT/"database"/folder).glob("[0-9][0-9][0-9]_*.sql"))
        if not files or [int(p.name[:3]) for p in files]!=list(range(1,len(files)+1)):
            raise RuntimeError("Invalid migration sequence: "+folder)
        result.append({"context":key,"files":[{"path":str(p.relative_to(ROOT)),"sha256":hashlib.sha256(p.read_bytes()).hexdigest()} for p in files]})
    return result
if __name__=="__main__":print(json.dumps(inventory(),indent=2))
