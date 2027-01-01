# Kian.DatabaseMigrator (.NET 10)

One migration executable for Windows, Linux and a one-shot Docker container. SQL Server remains the database. It is not an application or media worker, and it does not replace the Authorization/Radio base EF migrations.

## Safety and compatibility

- The ten versioned module SQL directories are embedded at build time. The executable can be published without copying SQL files separately.
- Plan (default) does not connect to SQL. Explicit apply plus exact prefix confirmation are required.
- Only a dedicated KianStaging-prefixed set of databases is supported (default KianStagingLocal). No deletion, automatic repair, or application-database migration.
- The tool uses the existing dbo.KianStagingMigrationJournal schema, exact source-file SHA-256, and the same session-lock name as the earlier staging runner. Existing completed compatible journals are reused, not re-applied. Failed/changed/unmanaged journals are rejected. Do not recalculate or alter stored hashes to bypass an error.
- Git preserves SQL file bytes across platforms. If a previous Windows checkout converted line endings before hashing, the journal can legitimately differ; stop for manual review and backup instead of modifying journal rows.
- SQL TLS encryption and certificate verification are the default. --trust-server-certificate is an explicit exception for isolated development only. Remote SQL requires --allow-remote. The SQL connection string is read from KIAN_MIGRATOR_CONNECTION (or ConnectionStrings__DefaultConnection); do not pass passwords on the command line or commit them.
- A privileged deployment account is required for creating databases and schema. Production runtime accounts must be separate, restricted accounts. This tool is an explicit deployment step, not an API startup migration.
- Application configuration and private storage, broker, FFmpeg and streaming services still require their own deployment settings.

## Windows (from repository root)

    dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --self-test
    dotnet run --project Kian.Tools/Kian.DatabaseMigrator

For local Radio development, the PowerShell launcher reads its configured base SQL connection, provisions the ten separate module DBs, sets module connection strings in the launch process and optionally starts Radio. No Python or SQLCMD:

    powershell -ExecutionPolicy Bypass -File .\deploy\local\Start-RadioModules.ps1
    powershell -ExecutionPolicy Bypass -File .\deploy\local\Start-RadioModules.ps1 -Apply -Run

For a self-signed local SQL certificate only add -TrustServerCertificate. The launcher stops on migration failure.

To publish an executable that does not require a preinstalled .NET runtime (choose the correct operating system architecture):

    dotnet publish Kian.Tools/Kian.DatabaseMigrator -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/database-migrator-win

## Linux

    dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --self-test
    dotnet run --project Kian.Tools/Kian.DatabaseMigrator -- --prefix KianStaging

Set KIAN_MIGRATOR_CONNECTION securely in the environment. The deployment identity and trusted SQL server address are required only for apply:

    dotnet run --project Kian.Tools/Kian.DatabaseMigrator -c Release -- --prefix KianStaging --apply --confirm-prefix KianStaging

Add --allow-remote for a non-loopback SQL address. For Linux x64 self-contained publishing:

    dotnet publish Kian.Tools/Kian.DatabaseMigrator -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/database-migrator-linux

## Docker (one-shot, independent of the web services)

Build the image on a connected build machine:

    docker build -f deploy/Dockerfile.database-migrator -t kian-database-migrator:local .
    docker run --rm --network none kian-database-migrator:local --self-test
    docker run --rm --network none kian-database-migrator:local --prefix KianStaging

Set KIAN_MIGRATOR_CONNECTION securely in the host shell (for example SQL server DNS on the SQL container network; never localhost for a separate SQL container). Use an existing network shared with the SQL Server or appropriate reachable SQL host. Replace YOUR_SQL_NETWORK with the actual network name:

    docker run --rm --network YOUR_SQL_NETWORK -e KIAN_MIGRATOR_CONNECTION kian-database-migrator:local --prefix KianStaging --apply --confirm-prefix KianStaging --allow-remote

The container exits after the migration finishes. Do not publish ports; no service listens. For an offline host transfer the image using docker save / docker load.

Optional staging compose overlay: after provisioning SQL connectivity and supplying the existing staging env file, run the explicit profile/job (it is not started by default):

    docker compose --env-file deploy/staging/.env -f deploy/staging/compose.yaml -f deploy/staging/compose.migrator.yaml --profile migrate run --rm --build database-migrator --prefix KianStaging --apply --confirm-prefix KianStaging --allow-remote

The host-supplied environment connection string is for the migrator only. Configure each Radio module runtime ConnectionStrings__ key (or KIAN_*_SQL in staging compose) to the corresponding prefix+context database, e.g. KianStagingLibrary and KianStagingMedia. Keep Radio and Authorization DefaultConnection databases unchanged. Start application containers only after successful provisioning. A self-signed test SQL container may require the explicit --trust-server-certificate flag; configure a trusted certificate for production.

## Validation

The backend workflow runs the catalog and parser fixtures on Windows. The staging workflow builds the native tool and Docker image, tests old journal compatibility and applies/replays all migrations in disposable SQL Server databases. It deliberately rejects incomplete/modified journals. These tests do not execute against your existing server.
