# Local Windows development only. Plan by default; apply explicitly.
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$Run,
    [switch]$TrustServerCertificate,
    [string]$DatabasePrefix = 'KianStagingLocal',
    [string]$LaunchProfile = 'http'
)
$ErrorActionPreference = 'Stop'
if ($Run -and -not $Apply) { throw '-Run requires -Apply.' }
if ($DatabasePrefix -cnotmatch '^KianStagingLocal[A-Za-z0-9_]{0,30}$') { throw 'Choose a dedicated KianStagingLocal database prefix.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$radio = Join-Path $root 'Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Api'
$runner = Join-Path $PSScriptRoot 'setup_modules.py'
$contexts = @('AccessControl','Advertising','Commercial','Learning','Library','Media','Notifications','Portal','Streaming','TenantProfile')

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
$sql = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
$sql.ConnectionString = $connection
if ([string]::IsNullOrWhiteSpace($sql.DataSource)) { throw 'SQL Server address is missing.' }
# Prevent accidental provisioning on remote/production instances. A local named SQL instance is supported.
if ($sql.DataSource -notmatch '^(localhost|127\.0\.0\.1|\.|\(local\)|\(localdb\))(\\[A-Za-z0-9_]+|,\d+)?$') {
    if ($sql.DataSource -notmatch ('^' + [regex]::Escape($env:COMPUTERNAME) + '(\\[A-Za-z0-9_]+|,\d+)?$')) {
        throw 'This local development helper requires a local SQL Server instance. Use the reviewed staging procedure for remote SQL.'
    }
}
if ($TrustServerCertificate) { Write-Warning 'SQL certificate validation is bypassed for local development only.' }
$argsForPython = @($runner, '--prefix', $DatabasePrefix, '--server', $sql.DataSource)
if ($sql.IntegratedSecurity) { $argsForPython += '--integrated' }
else { $argsForPython += @('--user', $sql.UserID) }
if ($TrustServerCertificate) { $argsForPython += '--trust-server-certificate' }
if ($Apply) { $argsForPython += @('--apply', '--confirm-prefix', $DatabasePrefix) }
$previousPassword = $env:SQLCMDPASSWORD
try {
    if (-not $sql.IntegratedSecurity) { $env:SQLCMDPASSWORD = $sql.Password }
    & python @argsForPython
    if ($LASTEXITCODE -ne 0) { throw 'Module provisioning stopped. Review the displayed error; do not bypass the journal.' }
} finally {
    $env:SQLCMDPASSWORD = $previousPassword
}
if (-not $Apply) { return }
# Configure only this shell; preserve the base Radio database and existing identity settings.
foreach ($context in $contexts) {
    $moduleSql = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $moduleSql.ConnectionString = $connection
    $moduleSql.InitialCatalog = $DatabasePrefix + $context
    $moduleSql.Encrypt = $true
    $moduleSql.TrustServerCertificate = [bool]$TrustServerCertificate
    [Environment]::SetEnvironmentVariable("ConnectionStrings__$context", $moduleSql.ConnectionString, 'Process')
}
Write-Host 'Ten module connection strings configured in this PowerShell session.'
if (-not $env:Storage__S3__Endpoint) { Write-Warning 'Media storage still requires a private S3 endpoint, bucket and credentials (environment or Radio configuration).' }
if ($Run) {
    Push-Location $radio
    try { & dotnet run --launch-profile $LaunchProfile }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw 'Radio did not start successfully.' }
}
