#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-staging-sql-$$"
tmp="$(mktemp -d)"
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; rm -rf "$tmp"; }
trap cleanup EXIT
export SQLCMDPASSWORD="Aa1!$(openssl rand -hex 24)"
echo "::add-mask::$SQLCMDPASSWORD"
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD="$SQLCMDPASSWORD" mcr.microsoft.com/mssql/server:2022-latest >/dev/null
# Test-only adapter executes real ODBC sqlcmd inside disposable SQL container.
# Trust bypass is confined to this fixture, never added to installer.
cat > "$tmp/sqlcmd" <<'SH'
#!/usr/bin/env bash
set -euo pipefail
[[ "$KIAN_FIXTURE_SQL_CONTAINER" == kian-staging-sql-* ]]
exec docker exec -i -e SQLCMDPASSWORD "$KIAN_FIXTURE_SQL_CONTAINER" /opt/mssql-tools18/bin/sqlcmd -C "$@"
SH
chmod 700 "$tmp/sqlcmd"
export KIAN_FIXTURE_SQL_CONTAINER="$name"
export PATH="$tmp:$PATH"
sql(){ sqlcmd -S localhost -U sa -d "$1" -b -I -h -1 -W -Q "$2" </dev/null; }
ready=0
for i in $(seq 1 90); do
  if sql master 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  sleep 2
done
[[ "$ready" == 1 ]]
python3 deploy/staging/migrate.py > "$tmp/inventory.json"
python3 - "$tmp/inventory.json" <<'PY' > "$tmp/contexts"
import json,sys
for x in json.load(open(sys.argv[1])):
    print(x["context"],len(x["files"]))
PY
apply(){ python3 deploy/staging/apply-migrations.py --context "$1" --database "$2" --server localhost --user sa --apply --confirm-database "$2"; }
tested=0
while read -r context count <&3; do
  db="KianStaging${context}"
  [[ "$db" =~ ^KianStaging[A-Za-z0-9_]+$ ]]
  sql master "CREATE DATABASE [$db]"
  apply "$context" "$db"
  sql "$db" "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM dbo.KianStagingMigrationJournal WHERE Completed=1)<>$count THROW 51000,'Wrong migration count',1;"
  apply "$context" "$db"
  sql "$db" "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM dbo.KianStagingMigrationJournal)<>$count THROW 51000,'Duplicate journal entry',1;"
  tested=$((tested+1))
done 3< "$tmp/contexts"
expected="$(wc -l < "$tmp/contexts")"
[[ "$tested" -eq "$expected" && "$tested" -eq 10 ]] || { echo "Incomplete migration context coverage"; exit 1; }
# Refuse dirty journal, altered digest, foreign context, unmanaged schema.
sql KianStagingLibrary "UPDATE dbo.KianStagingMigrationJournal SET Completed=0 WHERE Version=1"
if apply Library KianStagingLibrary; then echo "Dirty journal accepted"; exit 1; fi
sql KianStagingLibrary "UPDATE dbo.KianStagingMigrationJournal SET Completed=1,Digest=REPLICATE('0',64) WHERE Version=1"
if apply Library KianStagingLibrary; then echo "Changed digest accepted"; exit 1; fi
if apply Media KianStagingLibrary; then echo "Wrong context accepted"; exit 1; fi
sql master "CREATE DATABASE KianStagingUnmanaged"
sql KianStagingUnmanaged "CREATE TABLE dbo.ExistingData(Id int)"
if apply Library KianStagingUnmanaged; then echo "Unmanaged schema accepted"; exit 1; fi
echo "Disposable staging migration execution, replay and refusal tests passed."
