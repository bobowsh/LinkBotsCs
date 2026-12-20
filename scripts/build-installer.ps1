# Build the LinkBotsCs installer: the shell + a copy of the DSH runtime (node.exe + dsh-runtime),
# with the runtime pruned and patched the way LinkBots does, plus the factory payload.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1 -RuntimeDir D:\path\dsh-runtime -NodeExe C:\path\node.exe
#
# The installer is dist\LinkBotsCs-Setup.exe (NSIS; default root D:\LinkBots, app\ + data\).
# It carries ONE 7z payload (fast to unpack with the bundled 7za.exe) instead of tens of thousands
# of loose files - NSIS writing that many files one by one was very slow.
param(
  [string]$RuntimeDir = '',
  [string]$NodeExe = '',
  [string]$OutFile = '',
  [string]$SevenZip = '',
  [string]$FactoryPluginsDir = 'D:\LinkBots\data\profiles\linkbot\node_modules',
  [string]$FactorySkillsDir = 'D:\LinkBots\data\skills',
  [string]$OfficeCliDir = 'D:\nodejs\node_modules\officecli',
  [string]$OfficeCliSkillDir = 'D:\Users\bobowsh\.agents\skills\officecli'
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

if (-not $SevenZip) {
  $SevenZip = @('D:\LinkBots\app\resources\tools\7za.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
  if (-not $SevenZip) { $SevenZip = (Get-Command 7za.exe -ErrorAction SilentlyContinue).Source }
}
if (-not $SevenZip -or -not (Test-Path $SevenZip)) { throw '7za.exe not found. Pass -SevenZip <path to 7za.exe>.' }

if (-not $OutFile) { $OutFile = Join-Path $root 'dist\LinkBotsCs-Setup.exe' }

Write-Host "runtime: $RuntimeDir"
Write-Host "node:    $NodeExe"
Write-Host "7za:     $SevenZip"

dotnet publish (Join-Path $root 'src\LinkBotsCs\LinkBotsCs.csproj') -c Release -o (Join-Path $root 'dist\app')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

$stage = Join-Path $root 'dist\stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stage 'app\runtime') -Force | Out-Null

Copy-Item -Path (Join-Path $root 'dist\app\*') -Destination (Join-Path $stage 'app') -Recurse -Force
Copy-Item -LiteralPath $NodeExe -Destination (Join-Path $stage 'app\runtime\node.exe') -Force

# The runtime is thousands of files and ~1.6 GB: robocopy is much faster than Copy-Item here.
$rc = Start-Process -FilePath 'robocopy' -ArgumentList @(
  "`"$RuntimeDir`"",
  "`"$(Join-Path $stage 'app\runtime\dsh-runtime')`"",
  '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/NP'
) -Wait -PassThru -NoNewWindow
if ($rc.ExitCode -ge 8) { throw "robocopy failed: $($rc.ExitCode)" }

$stageRuntime = Join-Path $stage 'app\runtime\dsh-runtime'

# Prune the runtime (drop LibreOffice, electron, maps/docs/tests, other-platform prebuilds, nested
# zod copies) and apply the patches LinkBots applies (collapsed-sidebar rail; office rows off).
& $NodeExe (Join-Path $root 'scripts\prune-dsh-runtime.mjs') $stageRuntime
if ($LASTEXITCODE -ne 0) { throw "prune-dsh-runtime failed: $LASTEXITCODE" }
& $NodeExe (Join-Path $root 'scripts\patch-dsh-runtime.mjs') $stageRuntime
if ($LASTEXITCODE -ne 0) { throw "patch-dsh-runtime failed: $LASTEXITCODE" }

# Factory payload: the plugin bundles, the factory skills, and the officecli tool.
$factoryPluginNames = @('@kadaliao', 'dsh-screenshot', 'dsh-weknora-library', 'dshmarket', 'argparse', 'js-yaml', 'undici')
$factorySkillNames = @('editorial-diagram-system', 'grilling', 'pele-diagram', 'skill-creator', 'skillhub-cli', 'svg-to-visio')
$factory = Join-Path $stage 'app\factory'
New-Item -ItemType Directory -Path (Join-Path $factory 'plugins'), (Join-Path $factory 'skills') -Force | Out-Null

# A factory plugin may be a link to a development checkout (dsh-weknora-library is): copy what the
# package ships and leave its repo furniture (.git, .worktrees, node_modules) behind.
$factoryCopyExcludes = @('.git', '.worktrees', 'node_modules', '.npm-cache', '*.pdb')

foreach ($name in $factoryPluginNames) {
  $src = Join-Path $FactoryPluginsDir $name
  if (-not (Test-Path -LiteralPath $src)) { throw "factory plugin not found: $src" }
  $item = Get-Item -LiteralPath $src -Force
  if ($item.LinkType) {
    $target = $item.Target
    if ($target -is [array]) { $target = $target[0] }
    if (-not [IO.Path]::IsPathRooted($target)) { $target = Join-Path (Split-Path -Parent $src) $target }
    $src = [IO.Path]::GetFullPath($target)
  }
  $dest = Join-Path $factory "plugins\$name"
  New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
  $copyArgs = @("`"$src`"", "`"$dest`"", '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/NP')
  foreach ($exclude in $factoryCopyExcludes) { $copyArgs += '/XD'; $copyArgs += $exclude }
  $copyArgs += '/XF'; $copyArgs += '*.pdb'
  $rc = Start-Process -FilePath 'robocopy' -ArgumentList $copyArgs -Wait -PassThru -NoNewWindow
  if ($rc.ExitCode -ge 8) { throw "factory plugin copy failed for $name : $($rc.ExitCode)" }
}

foreach ($name in $factorySkillNames) {
  $src = Join-Path $FactorySkillsDir $name
  if (-not (Test-Path -LiteralPath $src)) { throw "factory skill not found: $src" }
  Copy-Item -LiteralPath $src -Destination (Join-Path $factory "skills\$name") -Recurse -Force
}
if (-not (Test-Path -LiteralPath $OfficeCliSkillDir)) { throw "officecli skill not found: $OfficeCliSkillDir" }
Copy-Item -LiteralPath $OfficeCliSkillDir -Destination (Join-Path $factory 'skills\officecli') -Recurse -Force

if (-not (Test-Path -LiteralPath $OfficeCliDir)) { throw "officecli not found: $OfficeCliDir" }
Copy-Item -LiteralPath $OfficeCliDir -Destination (Join-Path $stage 'app\officecli') -Recurse -Force
# An `officecli` command for the shell tools: the bundled node + the npm wrapper, next to it.
$cmd = "@echo off`r`n`"%~dp0..\..\runtime\node.exe`" `"%~dp0officecli.js`" %*`r`n"
Set-Content -Path (Join-Path $stage 'app\officecli\bin\officecli.cmd') -Value $cmd -Encoding ASCII

Write-Host 'factory payload staged'

# No debug symbols in the installer: *.pdb is only for local debugging.
Get-ChildItem $stage -Recurse -File -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

# One solid 7z payload: a single file to copy, then 7za unpacks the tree quickly at install time.
$payload = Join-Path $root 'dist\payload.7z'
if (Test-Path $payload) { Remove-Item $payload -Force }
Write-Host 'packing payload.7z ...'
$pack = Start-Process -FilePath $SevenZip -ArgumentList @('a', '-t7z', '-mx=5', "`"$payload`"", '*', '-bsp0', '-bso0') -WorkingDirectory $stage -Wait -PassThru -NoNewWindow
if ($pack.ExitCode -ne 0) { throw "7za payload failed: $($pack.ExitCode)" }
Copy-Item -LiteralPath $payload -Destination (Join-Path $stage 'payload.7z') -Force
Copy-Item -LiteralPath $SevenZip -Destination (Join-Path $stage '7za.exe') -Force

$makensis = 'C:\Program Files (x86)\NSIS\makensis.exe'
if (-not (Test-Path $makensis)) { $makensis = (Get-Command makensis.exe -ErrorAction SilentlyContinue).Source }
if (-not $makensis) { throw 'makensis.exe (NSIS) not found.' }

$iconFile = Join-Path $root 'assets\LinkBotsCs.ico'
if (-not (Test-Path -LiteralPath $iconFile)) { throw "app icon not found: $iconFile" }

& $makensis "/DSTAGE_DIR=$stage" "/DOUT_FILE=$OutFile" "/DICON_FILE=$iconFile" (Join-Path $root 'installer\LinkBotsCs.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed: $LASTEXITCODE" }

Write-Host "installer -> $OutFile"
