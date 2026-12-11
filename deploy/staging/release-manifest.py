#!/usr/bin/env python3
"""Create a non-secret, reproducible release-candidate manifest."""
import hashlib,json,subprocess
from datetime import datetime,timezone
from pathlib import Path
from migrate import inventory
ROOT=Path(__file__).resolve().parents[2]
FILES=["deploy/staging/compose.yaml","deploy/staging/compose.media.yaml","deploy/Dockerfile.media-worker","deploy/staging/backup.py","deploy/staging/restore.py","deploy/staging/RELEASE-BACKUP-RESTORE.md"]
def main():
    commit=subprocess.check_output(["git","rev-parse","HEAD"],cwd=ROOT,text=True).strip()
    branch=subprocess.check_output(["git","branch","--show-current"],cwd=ROOT,text=True).strip()
    files={}
    for name in FILES:
        path=ROOT/name
        if not path.is_file(): raise RuntimeError("Required release file missing: "+name)
        files[name]=hashlib.sha256(path.read_bytes()).hexdigest()
    result={"schemaVersion":1,"releaseStatus":"candidate-not-production-certified","createdUtc":datetime.now(timezone.utc).isoformat(),"gitCommit":commit,"gitBranch":branch,"migrationContexts":inventory(),"deploymentFilesSha256":files,
            "productionGates":["trusted DNS and TLS verified","authenticated end-to-end API and portal smoke passed","S3 media upload, playback and restore drill passed","SQL Server off-host backup and isolated restore drill passed","PostgreSQL backup/restore drill passed if deployed","operator security and RPO/RTO sign-off"]}
    print(json.dumps(result,indent=2))
if __name__=="__main__": main()
