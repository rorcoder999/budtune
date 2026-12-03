# Builds dist\BudTune.exe: framework-dependent (needs the .NET 10 Desktop Runtime), single file, x64.
# About 26 MB: ~25 MB of it is the Windows SDK projection the Bluetooth control channel (WinRT RFCOMM) needs.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet publish src/BudTune.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o dist
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
# The measurements, plugins and impulses sit next to the exe (the project already copies them; this makes sure).
if (-not (Test-Path dist\assets)) { Copy-Item assets dist\assets -Recurse }
$mb = [math]::Round((Get-Item dist\BudTune.exe).Length / 1MB, 1)
Write-Host "dist\BudTune.exe: $mb MB"
if ($mb -gt 30) { throw "BudTune.exe is larger than 30 MB" }
