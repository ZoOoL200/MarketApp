@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0.." || exit /b 1
powershell.exe -NoLogo -NoProfile -Command ^
  "$ErrorActionPreference = 'Stop';" ^
  "$id = [guid]::NewGuid().ToString('N');" ^
  "$work = Join-Path ([IO.Path]::GetTempPath()) ('MarketApp-publish-' + $id);" ^
  "$outDir = Join-Path $env:LOCALAPPDATA 'MarketApp\Releases';" ^
  "$name = 'MarketApp-Cashier-win-x64-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $id.Substring(0,8) + '.zip';" ^
  "$zip = Join-Path $outDir $name; $part = $zip + '.part';" ^
  "try {" ^
    "[IO.Directory]::CreateDirectory($work) | Out-Null;" ^
    "dotnet publish '.\src\MarketApp.Cashier\MarketApp.Cashier.csproj' -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o $work;" ^
    "if ($LASTEXITCODE -ne 0) { throw 'Cashier publish failed.' }" ^
    "foreach ($file in 'MarketApp.Cashier.exe','coreclr.dll','PresentationFramework.dll') { if (-not [IO.File]::Exists((Join-Path $work $file))) { throw ('Missing runtime or executable: ' + $file) } }" ^
    "[IO.Directory]::CreateDirectory($outDir) | Out-Null;" ^
    "Add-Type -AssemblyName System.IO.Compression.FileSystem;" ^
    "[IO.Compression.ZipFile]::CreateFromDirectory($work, $part);" ^
    "[IO.File]::Move($part, $zip); Write-Host ('Windows package: ' + $zip);" ^
  "} finally {" ^
    "if ([IO.File]::Exists($part)) { [IO.File]::Delete($part) }" ^
    "if ([IO.Directory]::Exists($work)) { [IO.Directory]::Delete($work, $true) }" ^
  "}"
set "publishResult=%errorlevel%"
popd
exit /b %publishResult%
