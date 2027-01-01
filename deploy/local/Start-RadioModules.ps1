# Local Windows development only. Plan by default; apply explicitly.
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$Run,
    [switch]$TrustServerCertificate,
    [switch]$Grouped,
    [string]$DatabasePrefix = 'KianStagingLocal',
    [string]$LaunchProfile = 'http'
)
$ErrorActionPreference = 'Stop'
if ($Run -and -not $Apply) { throw '-Run requires -Apply.' }
if ($Grouped) {
    if (-not $PSBoundParameters.ContainsKey('DatabasePrefix')) { $DatabasePrefix = 'KianStagingGroupedLocal' }
    if ($DatabasePrefix -cnotmatch '^KianStagingGroupedLocal[A-Za-z0-9_]{0,28}$') { throw 'Choose a dedicated KianStagingGroupedLocal database prefix.' }
} elseif ($DatabasePrefix -cnotmatch '^KianStagingLocal[A-Za-z0-9_]{0,30}$') {
    throw 'Choose a dedicated KianStagingLocal database prefix.'
}
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$radio = Join-Path $root 'Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Api'
$runner = Join-Path $root 'Kian.Tools/Kian.DatabaseMigrator/Kian.DatabaseMigrator.csproj'
$contexts = @('AccessControl','Advertising','Commercial','Learning','Library','Media','Notifications','Portal','Streaming','TenantProfile')

$migratorArgs = @('--prefix', $DatabasePrefix)
if ($Grouped) { $migratorArgs += '--grouped' }
if (-not $Apply) {
    & dotnet run --project $runner -- @migratorArgs
    if ($LASTEXITCODE -ne 0) { throw 'Migration plan failed.' }
    return
}
# Read the Radio connection, never modify tracked appsettings files or print secrets.
$connection = $env:ConnectionStrings__DefaultConnection
if ([string]::IsNullOrWhiteSpace($connection)) {
    $base = Get-Content (Join-Path $radio 'appsettings.json') -Raw | ConvertFrom-Json
    $connection = $base.ConnectionStrings.DefaultConnection
    $developmentPath = Join-Path $radio 'appsettings.Development.json'
    if (Test-Path $developmentPath) {
        $development = Get-Content $developmentPath -Raw | ConvertFrom-Json
        if ($development.ConnectionStrings.DefaultConnection) { $connection = $development.ConnectionStrings.DefaultConnection }
    }
}
if ([string]::IsNullOrWhiteSpace($connection)) { throw 'Set ConnectionStrings__DefaultConnection in this PowerShell session.' }
# Use the constructor and SQL keyword indexer: Windows PowerShell adapts this builder as IDictionary.
$sql = [System.Data.SqlClient.SqlConnectionStringBuilder]::new([string]$connection)
$dataSource = [string]$sql['Data Source']
if ([string]::IsNullOrWhiteSpace($dataSource)) { throw 'SQL Server address is missing.' }
# Prevent accidental provisioning on remote/production instances. A local named SQL instance is supported.
if ($dataSource -notmatch '^(localhost|127\.0\.0\.1|\.|\(local\)|\(localdb\))(\\[A-Za-z0-9_]+|,\d+)?$') {
    if ($dataSource -notmatch ('^' + [regex]::Escape($env:COMPUTERNAME) + '(\\[A-Za-z0-9_]+|,\d+)?$')) {
        throw 'This local development helper requires a local SQL Server instance. Use the reviewed staging procedure for remote SQL.'
    }
}
if ($TrustServerCertificate) { $migratorArgs += '--trust-server-certificate' }
$migratorArgs += @('--apply', '--confirm-prefix', $DatabasePrefix)
$previousConnection = $env:KIAN_MIGRATOR_CONNECTION
try {
    $env:KIAN_MIGRATOR_CONNECTION = $connection
    & dotnet run --project $runner -- @migratorArgs
    if ($LASTEXITCODE -ne 0) { throw 'Module provisioning stopped. Inspect the journal before retrying.' }
} finally {
    $env:KIAN_MIGRATOR_CONNECTION = $previousConnection
}
# Grouped mode targets only fresh, separately named staging databases.
# Legacy mode keeps the existing base Radio database and identity configuration.
$groups = @{
    AccessControl='Platform'; Notifications='Platform'; Portal='Platform'; TenantProfile='Platform'
    Advertising='Commerce'; Commercial='Commerce'
    Library='Media'; Media='Media'; Streaming='Media'; Learning='Learning'
}
if ($Grouped) {
    Write-Warning 'Fresh grouped staging databases only. Existing tenants and media metadata are NOT copied.'
    $platformSql = [System.Data.SqlClient.SqlConnectionStringBuilder]::new([string]$connection)
    $platformSql['Initial Catalog'] = $DatabasePrefix + 'Platform'
    $platformSql['Encrypt'] = $true
    $platformSql['TrustServerCertificate'] = [bool]$TrustServerCertificate
    $env:ConnectionStrings__DefaultConnection = $platformSql.ToString()
    $env:DatabaseLayout__Mode = 'Grouped'
    $env:DatabaseLayout__Prefix = $DatabasePrefix
} else {
    $env:DatabaseLayout__Mode = 'Legacy'
    Remove-Item Env:DatabaseLayout__Prefix -ErrorAction SilentlyContinue
}
foreach ($context in $contexts) {
    $moduleSql = [System.Data.SqlClient.SqlConnectionStringBuilder]::new([string]$connection)
    $databaseSuffix = if ($Grouped) { $groups[$context] } else { $context }
    $moduleSql['Initial Catalog'] = $DatabasePrefix + $databaseSuffix
    $moduleSql['Encrypt'] = $true
    $moduleSql['TrustServerCertificate'] = [bool]$TrustServerCertificate
    [Environment]::SetEnvironmentVariable("ConnectionStrings__$context", $moduleSql.ToString(), 'Process')
}
if ($Grouped) { Write-Host 'Grouped staging: four databases with ten module schemas; Authorization remains separate.' }
else { Write-Host 'Ten module connection strings configured in this PowerShell session.' }
if (-not $env:Storage__S3__Endpoint) { Write-Warning 'Media storage still requires a private S3 endpoint, bucket and credentials (environment or Radio configuration).' }
if ($Run) {
    Push-Location $radio
    try { & dotnet run --launch-profile $LaunchProfile }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw 'Radio did not start successfully.' }
}
