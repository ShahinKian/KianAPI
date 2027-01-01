#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-staging-sql-$$"
tmp="$(mktemp -d)"
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; rm -rf "$tmp"; }
trap cleanup EXIT
export SQLCMDPASSWORD="Aa1!$(openssl rand -hex 24)"
echo "::add-mask::$SQLCMDPASSWORD"
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD="$SQLCMDPASSWORD" -p 127.0.0.1::1433 mcr.microsoft.com/mssql/server:2022-latest >/dev/null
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
# Native runner must understand Python-written journals and produce the same raw hashes.
port="$(docker port "$name" 1433/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$port" =~ ^[0-9]+$ ]]
export KIAN_MIGRATOR_CONNECTION="Server=127.0.0.1,$port;Database=master;User ID=sa;Password=$SQLCMDPASSWORD;Encrypt=True;TrustServerCertificate=True"
native(){ dotnet run --project Kian.Tools/Kian.DatabaseMigrator -c Release --no-build -- --prefix "$1" --apply --confirm-prefix "$1" --trust-server-certificate; }
native KianStaging
native KianStagingNative
native KianStagingNative
while read -r context count <&3; do
  sql "KianStagingNative$context" "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM dbo.KianStagingMigrationJournal WHERE Completed=1)<>$count THROW 51000,'Wrong native migration count',1;"
done 3< "$tmp/contexts"
# Verify fail-closed native journal protection using disposable fixture only.
sql KianStagingNativeLibrary "UPDATE dbo.KianStagingMigrationJournal SET Completed=0 WHERE Version=1"
if native KianStagingNative; then echo "Native runner accepted incomplete journal"; exit 1; fi
sql KianStagingNativeLibrary "UPDATE dbo.KianStagingMigrationJournal SET Completed=1,Digest=REPLICATE('0',64) WHERE Version=1"
if native KianStagingNative; then echo "Native runner accepted changed digest"; exit 1; fi
# Grouped layout is a separate opt-in: four databases, ten independently verified journals.
grouped(){ dotnet run --project Kian.Tools/Kian.DatabaseMigrator -c Release --no-build -- --grouped --prefix "$1" --apply --confirm-prefix "$1" --trust-server-certificate; }
grouped KianStagingGroupedFixture
grouped KianStagingGroupedFixture
sql master "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM sys.databases WHERE name LIKE 'KianStagingGroupedFixture%')<>4 THROW 51000,'Wrong grouped database count',1;"
while read -r context count <&3; do
  case "$context" in
    AccessControl) group=Platform; schema=access_control;;
    Notifications) group=Platform; schema=notifications;;
    Portal) group=Platform; schema=portal;;
    TenantProfile) group=Platform; schema=tenant_profile;;
    Advertising) group=Commerce; schema=advertising;;
    Commercial) group=Commerce; schema=commercial;;
    Library) group=Media; schema=library;;
    Media) group=Media; schema=media;;
    Streaming) group=Media; schema=streaming;;
    Learning) group=Learning; schema=learning;;
    *) echo "Unknown grouped context"; exit 1;;
  esac
  sql "KianStagingGroupedFixture$group" "SET NOCOUNT ON; IF (SELECT COUNT(*) FROM [$schema].KianStagingMigrationJournal WHERE Completed=1 AND ContextName=N'$context')<>$count THROW 51000,'Wrong grouped journal',1; IF NOT EXISTS(SELECT 1 FROM sys.tables WHERE schema_id=SCHEMA_ID(N'$schema') AND name<>N'KianStagingMigrationJournal') THROW 51000,'Module tables missing',1;"
done 3< "$tmp/contexts"
dotnet run --project tests/GlobalizationEfIntegration/GlobalizationEfIntegration.csproj -c Release --no-build -- --grouped
sql KianStagingGroupedFixtureMedia "UPDATE library.KianStagingMigrationJournal SET Completed=0 WHERE Version=1"
if dotnet run --project tests/GlobalizationEfIntegration/GlobalizationEfIntegration.csproj -c Release --no-build -- --grouped; then echo "Grouped runtime accepted incomplete migration"; exit 1; fi
sql KianStagingGroupedFixtureMedia "UPDATE library.KianStagingMigrationJournal SET Completed=1 WHERE Version=1"
sql KianStagingGroupedFixtureMedia "UPDATE library.KianStagingMigrationJournal SET Digest=REPLICATE('0',64) WHERE Version=1"
if grouped KianStagingGroupedFixture; then echo "Grouped runner accepted changed digest"; exit 1; fi
sql master "CREATE DATABASE KianStagingGroupedUnmanagedPlatform"
sql KianStagingGroupedUnmanagedPlatform "CREATE TABLE dbo.ExistingData(Id int)"
if grouped KianStagingGroupedUnmanaged; then echo "Grouped runner accepted unmanaged database"; exit 1; fi
unset KIAN_MIGRATOR_CONNECTION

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
