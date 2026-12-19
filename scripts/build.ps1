# Build the LinkBotsCs shell into dist\app (framework-dependent, win-x64).
# Usage: powershell -ExecutionPolicy Bypass -File scripts\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'dist\app'
dotnet publish (Join-Path $root 'src\LinkBotsCs\LinkBotsCs.csproj') -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }
Write-Host "LinkBotsCs published -> $out"
