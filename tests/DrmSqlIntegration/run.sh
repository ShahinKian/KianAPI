#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-drm-sql-$RANDOM-$$"
password="Aa1!$(openssl rand -hex 24)"
echo "::add-mask::$password"
export MSSQL_SA_PASSWORD="$password"
cleanup() { docker rm -f "$name" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD -e MSSQL_PID=Developer mcr.microsoft.com/mssql/server:2022-latest >/dev/null
sql() { docker exec -i -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b "$@"; }
ready=0
for i in $(seq 1 90); do
  if sql -Q 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  sleep 2
done
if [[ "$ready" != 1 ]]; then echo "SQL Server did not become ready"; exit 1; fi
sql -Q 'CREATE DATABASE KianDrmFixture'
for migration in database/library/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianDrmFixture < "$migration"
done
sql -d KianDrmFixture < tests/DrmSqlIntegration/setup.sql
# Two independent SQL connections compete for the same lease.
sql -d KianDrmFixture -h -1 -W < tests/DrmSqlIntegration/claim.sql > /tmp/"$name".a &
p1=$!
sql -d KianDrmFixture -h -1 -W < tests/DrmSqlIntegration/claim.sql > /tmp/"$name".b &
p2=$!
wait "$p1"
wait "$p2"
[[ "$(cat /tmp/"$name".{a,b} | tr -d '\r' | grep -c '^CLAIMED:1$')" == 1 ]]
[[ "$(cat /tmp/"$name".{a,b} | tr -d '\r' | grep -c '^CLAIMED:0$')" == 1 ]]
rm -f /tmp/"$name".{a,b}
sql -d KianDrmFixture < tests/DrmSqlIntegration/assert.sql
