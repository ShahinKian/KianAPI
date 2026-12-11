#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-backup-sql-$$"; tmp="$(mktemp -d)"; backup_dir="$tmp/backup"
mkdir -p "$backup_dir"; chmod 777 "$backup_dir"
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; rm -rf "$tmp"; }
trap cleanup EXIT
export SQLCMDPASSWORD="Aa1!$(openssl rand -hex 24)"
echo "::add-mask::$SQLCMDPASSWORD"
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD="$SQLCMDPASSWORD" -v "$backup_dir:/var/opt/mssql/backup" mcr.microsoft.com/mssql/server:2022-latest >/dev/null
cat > "$tmp/sqlcmd" <<'SH'
#!/usr/bin/env bash
set -euo pipefail
[[ "$KIAN_FIXTURE_SQL_CONTAINER" == kian-backup-sql-* ]]
exec docker exec -i -e SQLCMDPASSWORD "$KIAN_FIXTURE_SQL_CONTAINER" /opt/mssql-tools18/bin/sqlcmd -C "$@"
SH
chmod 700 "$tmp/sqlcmd"
export KIAN_FIXTURE_SQL_CONTAINER="$name" PATH="$tmp:$PATH"
sql(){ sqlcmd -S localhost -U sa -d "$1" -b -I -h -1 -W -Q "$2" </dev/null; }
ready=0
for i in $(seq 1 90); do if sql master 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi; sleep 2; done
[[ "$ready" == 1 ]]
for context in AUTH RADIO ACCESSCONTROL ADVERTISING COMMERCIAL LEARNING LIBRARY MEDIA NOTIFICATIONS PORTAL STREAMING TENANTPROFILE; do
  db="KianStaging$context"; sql master "CREATE DATABASE [$db]"
  sql "$db" "CREATE TABLE dbo.BackupProbe(Id int NOT NULL PRIMARY KEY,Value nvarchar(100) NOT NULL); INSERT dbo.BackupProbe VALUES(1,N'backup-restore-ok');"
  var="KIAN_"$context"_SQL"
  export "$var=Server=localhost;Database=$db;User Id=sa;Password=$SQLCMDPASSWORD;Encrypt=true;TrustServerCertificate=false"
done
export KIAN_BACKUP_SQL="Server=localhost;Database=master;User Id=sa;Password=$SQLCMDPASSWORD;Encrypt=true;TrustServerCertificate=false"
export KIAN_BACKUP_SQL_DIR=/var/opt/mssql/backup KIAN_BACKUP_HOST_DIR="$backup_dir"
python3 tests/ReleaseIntegration/test_backup_restore.py
sudo -E env "PATH=$PATH" python3 deploy/staging/backup.py
sudo -E env "PATH=$PATH" python3 deploy/staging/backup.py --apply --confirm KIAN-BACKUP-ONLY
manifest="$(find "$backup_dir" -maxdepth 1 -name 'kian-backup-*.json' -print -quit)"
[[ -n "$manifest" ]]
export KIAN_RESTORE_DATA_DIR=/var/opt/mssql/data KIAN_RESTORE_LOG_DIR=/var/opt/mssql/data
sudo -E env "PATH=$PATH" python3 deploy/staging/restore.py --manifest "$manifest" --source-database KianStagingAUTH --target-database KianRestoreTest_Auth --apply --confirm KIAN-RESTORE-NEW-DB
sql KianRestoreTest_Auth "IF (SELECT COUNT(*) FROM dbo.BackupProbe WHERE Id=1 AND Value=N'backup-restore-ok')<>1 THROW 51000,'Restored data mismatch',1;"
if sudo -E env "PATH=$PATH" python3 deploy/staging/restore.py --manifest "$manifest" --source-database KianStagingAUTH --target-database KianRestoreTest_Auth --apply --confirm KIAN-RESTORE-NEW-DB; then echo "Restore overwrote an existing target"; exit 1; fi
echo "SQL Server full backup, checksum verification, isolated restore and overwrite refusal passed."
