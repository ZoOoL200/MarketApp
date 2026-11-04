[CmdletBinding()]
param([switch]$WithPostgres)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
$previousDatabase = [Environment]::GetEnvironmentVariable('MARKETAPP_TEST_POSTGRES', 'Process')
Push-Location $repo
try {
    if ($WithPostgres) {
        if ([string]::IsNullOrWhiteSpace($previousDatabase)) {
            throw 'Set MARKETAPP_TEST_POSTGRES privately to a disposable test database first.'
        }
        Write-Host 'Running PostgreSQL tests against the explicitly configured TEST database.'
    } else {
        [Environment]::SetEnvironmentVariable('MARKETAPP_TEST_POSTGRES', $null, 'Process')
        Write-Host 'Using isolated SQLite. Five PostgreSQL tests will be skipped.'
    }
    & dotnet build MarketApp.slnx --configuration Release -m:1 --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Build failed. Review the output above.' }
    & dotnet test MarketApp.slnx --configuration Release --no-build -m:1 --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed. Review the output above.' }
    Write-Host 'Build and selected tests succeeded. Complete docs/completion/scope-update.md and acceptance.md before deployment.'
} finally {
    [Environment]::SetEnvironmentVariable('MARKETAPP_TEST_POSTGRES', $previousDatabase, 'Process')
    Pop-Location
}
