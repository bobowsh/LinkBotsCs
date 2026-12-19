# Build the LinkBotsCs installer: the shell + a copy of the DSH runtime (node.exe + dsh-runtime).
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1 -RuntimeDir D:\path\dsh-runtime -NodeExe C:\path\node.exe
#
# The installer is dist\LinkBotsCs-Setup.exe (NSIS; default folder D:\LinkBots-cs).
param(
  [string]$RuntimeDir = '',
  [string]$NodeExe = '',
  [string]$OutFile = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $RuntimeDir) {
  $candidates = @(
    (Join-Path $root 'runtime\dsh-runtime'),
    'D:\LinkBots\app\resources\dsh-runtime'
  )
  $RuntimeDir = $candidates | Where-Object { Test-Path (Join-Path $_ 'node_modules\@deepseek-ai\dsh\package.json') } | Select-Object -First 1
}
if (-not $RuntimeDir) { throw 'DSH runtime not found. Pass -RuntimeDir <dir containing node_modules\@deepseek-ai\dsh>.' }
if (-not (Test-Path (Join-Path $RuntimeDir 'node_modules\@deepseek-ai\dsh\package.json'))) { throw "not a DSH runtime: $RuntimeDir" }

if (-not $NodeExe) { $NodeExe = (Get-Command node.exe -ErrorAction SilentlyContinue).Source }
if (-not $NodeExe -or -not (Test-Path $NodeExe)) { throw 'node.exe not found. Pass -NodeExe <path to node.exe>.' }

if (-not $OutFile) { $OutFile = Join-Path $root 'dist\LinkBotsCs-Setup.exe' }

Write-Host "runtime: $RuntimeDir"
Write-Host "node:    $NodeExe"

dotnet publish (Join-Path $root 'src\LinkBotsCs\LinkBotsCs.csproj') -c Release -o (Join-Path $root 'dist\app')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

$stage = Join-Path $root 'dist\stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stage 'app') | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'runtime') | Out-Null

Copy-Item -Path (Join-Path $root 'dist\app\*') -Destination (Join-Path $stage 'app') -Recurse -Force
Copy-Item -LiteralPath $NodeExe -Destination (Join-Path $stage 'runtime\node.exe') -Force

# The runtime is thousands of files and ~1.6 GB: robocopy is much faster than Copy-Item here.
$rc = Start-Process -FilePath 'robocopy' -ArgumentList @(
  "`"$RuntimeDir`"",
  "`"$(Join-Path $stage 'runtime\dsh-runtime')`"",
  '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/NP'
) -Wait -PassThru -NoNewWindow
if ($rc.ExitCode -ge 8) { throw "robocopy failed: $($rc.ExitCode)" }

$makensis = 'C:\Program Files (x86)\NSIS\makensis.exe'
if (-not (Test-Path $makensis)) { $makensis = (Get-Command makensis.exe -ErrorAction SilentlyContinue).Source }
if (-not $makensis) { throw 'makensis.exe (NSIS) not found.' }

& $makensis "/DSTAGE_DIR=$stage" "/DOUT_FILE=$OutFile" (Join-Path $root 'installer\LinkBotsCs.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed: $LASTEXITCODE" }

Write-Host "installer -> $OutFile"
