[CmdletBinding()]
param(
    [switch]$BackupConfirmed
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $BackupConfirmed) {
    throw 'Back up your local test database first, then run with -BackupConfirmed.'
}

$repo = Split-Path $PSScriptRoot -Parent
Get-Command dotnet -ErrorAction Stop | Out-Null

$previousConnection = [Environment]::GetEnvironmentVariable(
    'ConnectionStrings__MarketDatabase', 'Process'
)

$previousEnvironment = [Environment]::GetEnvironmentVariable(
    'ASPNETCORE_ENVIRONMENT', 'Process'
)

$previousDotnetEnvironment = [Environment]::GetEnvironmentVariable(
    'DOTNET_ENVIRONMENT', 'Process'
)

$secret = $null
$connection = $null
$parsed = $null

Push-Location -LiteralPath $repo

try {
    $secret = Read-Host `
        'Paste the LOCAL test PostgreSQL connection string (input hidden)' `
        -AsSecureString

    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)

    try {
        $connection = [Runtime.InteropServices.Marshal]::PtrToStringBSTR(
            $pointer
        )
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    }

    $parsed = New-Object System.Data.Common.DbConnectionStringBuilder

    try {
        # Call the actual property setter directly.
        $parsed.set_ConnectionString($connection)
    }
    catch {
        throw 'Invalid connection string. Its contents will not be printed.'
    }

    if (-not $parsed.ContainsKey('Host')) {
        throw 'The connection string must contain Host.'
    }

    if (-not $parsed.ContainsKey('Database')) {
        throw 'The connection string must contain Database.'
    }

    $hostName = ([string]$parsed['Host']).Trim()
    $databaseName = [string]$parsed['Database']

    if ($hostName -notin @('localhost', '127.0.0.1', '::1')) {
        throw 'This helper accepts LOCAL PostgreSQL only. Remote connections are refused.'
    }

    if ([string]::IsNullOrWhiteSpace($databaseName)) {
        throw 'Database cannot be empty.'
    }

    Write-Host "Target: local host $hostName, database $databaseName"

    $answer = Read-Host 'Type that database name to confirm the target'

    if ($answer -cne $databaseName) {
        throw 'Target confirmation did not match. No migration was run.'
    }

    [Environment]::SetEnvironmentVariable(
        'ConnectionStrings__MarketDatabase', $connection, 'Process'
    )

    [Environment]::SetEnvironmentVariable(
        'ASPNETCORE_ENVIRONMENT', 'Development', 'Process'
    )

    [Environment]::SetEnvironmentVariable(
        'DOTNET_ENVIRONMENT', 'Development', 'Process'
    )

    & dotnet tool restore

    if ($LASTEXITCODE -ne 0) {
        throw 'Tool restore failed. No migration was run.'
    }

    & dotnet build src/MarketApp.Api `
        --configuration Release `
        -m:1 `
        --nologo

    if ($LASTEXITCODE -ne 0) {
        throw 'Build failed. No migration was run.'
    }

    & dotnet ef database update SeparatePurchaseReceiptAndStockSnapshots `
        --project src/MarketApp.Infrastructure `
        --startup-project src/MarketApp.Api `
        --configuration Release `
        --no-build `
        -- --environment Development

    if ($LASTEXITCODE -ne 0) {
        throw 'Migration failed. Keep the API stopped and share the error without secrets.'
    }

    Write-Host 'Local schema updated successfully.'
}
finally {
    [Environment]::SetEnvironmentVariable(
        'ConnectionStrings__MarketDatabase', $previousConnection, 'Process'
    )

    [Environment]::SetEnvironmentVariable(
        'ASPNETCORE_ENVIRONMENT', $previousEnvironment, 'Process'
    )

    [Environment]::SetEnvironmentVariable(
        'DOTNET_ENVIRONMENT', $previousDotnetEnvironment, 'Process'
    )

    $connection = $null

    if ($null -ne $parsed) {
        $parsed.Clear()
    }

    if ($null -ne $secret) {
        $secret.Dispose()
    }

    Pop-Location
}