#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-drm-sql-$RANDOM-$$"
password="Aa1!$(openssl rand -hex 24)"
echo "::add-mask::$password"
export MSSQL_SA_PASSWORD="$password"
cleanup() { docker rm -f "$name" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD -e MSSQL_PID=Developer -p 127.0.0.1::1433 mcr.microsoft.com/mssql/server:2022-latest >/dev/null
sql() { docker exec -i -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -I -b -l 10 -t 60 "$@"; }
sql_file() { { printf '%s\n' 'SET ANSI_NULLS ON;' 'SET ANSI_PADDING ON;' 'SET ANSI_WARNINGS ON;' 'SET ARITHABORT ON;' 'SET CONCAT_NULL_YIELDS_NULL ON;' 'SET QUOTED_IDENTIFIER ON;' 'SET NUMERIC_ROUNDABORT OFF;' 'GO'; cat "$1"; } | sql -d KianDrmFixture "${@:2}"; }
ready=0
for i in $(seq 1 90); do
  if sql -Q 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  sleep 2
done
if [[ "$ready" != 1 ]]; then echo "SQL Server did not become ready"; exit 1; fi
sql -Q 'CREATE DATABASE KianDrmFixture'
for migration in database/library/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql_file "$migration"
done
sql_file tests/DrmSqlIntegration/setup.sql
# Two independent SQL connections compete for the same lease.
sql_file tests/DrmSqlIntegration/claim.sql -h -1 -W > /tmp/"$name".a &
p1=$!
sql_file tests/DrmSqlIntegration/claim.sql -h -1 -W > /tmp/"$name".b &
p2=$!
wait "$p1"
wait "$p2"
[[ "$(cat /tmp/"$name".{a,b} | tr -d '\r' | grep -c '^CLAIMED:1$')" == 1 ]]
[[ "$(cat /tmp/"$name".{a,b} | tr -d '\r' | grep -c '^CLAIMED:0$')" == 1 ]]
rm -f /tmp/"$name".{a,b}
sql_file tests/DrmSqlIntegration/assert.sql
sql_file tests/DrmSqlIntegration/regional.sql
sql -Q 'CREATE DATABASE KianTenantProfileFixture'
for migration in database/tenant-profile/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianTenantProfileFixture < "$migration"
done
sql -d KianTenantProfileFixture < tests/DrmSqlIntegration/localization.sql

# Media schemas are isolated from library and profile fixtures.
sql -Q 'CREATE DATABASE KianMediaFixture'
media_file() { { printf '%s\n' 'SET ANSI_NULLS ON;' 'SET ANSI_PADDING ON;' 'SET ANSI_WARNINGS ON;' 'SET ARITHABORT ON;' 'SET CONCAT_NULL_YIELDS_NULL ON;' 'SET QUOTED_IDENTIFIER ON;' 'SET NUMERIC_ROUNDABORT OFF;' 'GO'; cat "$1"; } | sql -d KianMediaFixture; }
for migration in database/media/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  media_file "$migration"
done
media_file tests/MediaIntegration/tracks.sql

sql -Q 'CREATE DATABASE KianCommercialFixture'
for migration in database/commercial/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianCommercialFixture < "$migration"
done
sql -d KianCommercialFixture < tests/DrmSqlIntegration/commercial.sql

sql -Q 'CREATE DATABASE KianAdvertisingFixture'
for migration in database/advertising/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianAdvertisingFixture < "$migration"
done

sql -Q 'CREATE DATABASE KianStreamingFixture'
for migration in database/streaming/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianStreamingFixture < "$migration"
done
sql -d KianStreamingFixture < tests/DrmSqlIntegration/streaming.sql

sql -Q 'CREATE DATABASE KianLearningFixture'
for migration in database/learning/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianLearningFixture < "$migration"
done

sql -Q 'CREATE DATABASE KianPortalFixture'
for migration in database/portal/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianPortalFixture < "$migration"
done

sql -Q 'CREATE DATABASE KianNotificationFixture'
for migration in database/notifications/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianNotificationFixture < "$migration"
done

sql -Q 'CREATE DATABASE KianAccessControlFixture'
for migration in database/access-control/[0-9][0-9][0-9]_*.sql; do
  echo "Applying $migration"
  sql -d KianAccessControlFixture < "$migration"
done

# Bind only loopback, use dynamically allocated port and ephemeral masked password.
port="$(docker port "$name" 1433/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$port" =~ ^[0-9]+$ ]]
export KIAN_EF_FIXTURE_CONNECTION="Server=127.0.0.1,$port;Database=KianDrmFixture;User ID=sa;Password=$password;Encrypt=True;TrustServerCertificate=True;Connect Timeout=10"
timeout --kill-after=5s 90s dotnet tests/GlobalizationEfIntegration/bin/Release/net10.0/GlobalizationEfIntegration.dll
unset KIAN_EF_FIXTURE_CONNECTION
